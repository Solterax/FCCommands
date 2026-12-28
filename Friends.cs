using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Hooking;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private Hook<InfoProxyCommonList.Delegates.ApplyFilters>? friendHook;
    private string friendQuery = "";
    private string[] friendTerms = [];
    private bool filteringFriends;
    private readonly IAddonLifecycle addonLifecycle;
    private readonly ExtraRules.FriendRow[] filteredRows = new ExtraRules.FriendRow[400];
    private readonly ExtraRules.FriendRow[] currentRows = new ExtraRules.FriendRow[400];
    private int filteredCount = -1, displayedCount;
    private InfoProxyCommonList.DisplayGroup filteredGroup;
    private long nextFriendCheck;

    private static int ReadFriendRows(InfoProxyCommonList* list, ExtraRules.FriendRow[] rows)
    {
        int count = (int)Math.Min(list->GetEntryCount(),(uint)rows.Length);
        for (int i = 0; i < count; i++)
        {
            var entry = list->GetEntry((uint)i);
            rows[i] = entry == null ? default : new(entry->ContentId,entry->HomeWorld,(int)entry->Group);
        }
        return count;
    }

    private void RefreshFriendFilter(AddonEvent evt, AddonArgs args) => CheckFriendOrder();

    // Online-first sorting can rearrange the native records after ApplyFilters
    // has put the matches at the front. Check both sides of the UI refresh.
    private void CheckFriendOrder()
    {
        if (!config.FriendSearch || filteringFriends || friendTerms.Length == 0 || objects.LocalPlayer == null) return;
        var list = (InfoProxyCommonList*)InfoProxyFriendList.Instance();
        if (list == null) return;
        int count = ReadFriendRows(list,currentRows);
        var numbers = FriendListNumberArray.Instance();
        if (filteredCount != count || filteredGroup != list->FilterGroup ||
            (numbers != null && numbers->FriendCountInGroup != displayedCount) ||
            ExtraRules.FriendRowsChanged(filteredRows.AsSpan(0,count),currentRows.AsSpan(0,count)))
            list->ApplyFilters();
    }

    private void SetFriendSearch(bool on)
    {
        config.FriendSearch = false;
        if (!on)
        {
            ClearFriendFilter();
            friendHook?.Disable();
            return;
        }
        try
        {
            friendHook ??= interop.HookFromAddress<InfoProxyCommonList.Delegates.ApplyFilters>(
                InfoProxyCommonList.MemberFunctionPointers.ApplyFilters, FilterFriends);
            friendHook.Enable();
            config.FriendSearch = true;
        }
        catch (Exception ex) { Warn($"Friends List Search unavailable ({ex.GetType().Name})."); }
    }

    private void ClearFriendFilter()
    {
        if (friendQuery.Length == 0) return;
        friendQuery = "";
        friendTerms = [];
        if (objects.LocalPlayer == null) return;
        var list = InfoProxyFriendList.Instance();
        if (list != null) list->ApplyFilters();
    }

    private bool CoversFriendSearch(string name,int index,Vector2 origin,Vector2 size)
    {
        var menu = (FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)gui.GetAddonByName(name,index).Address;
        if (menu == null || !menu->IsVisible) return false;
        return !menu->IsReady || ExtraRules.CoversSearch(origin.X,origin.Y,size.X,size.Y,
            menu->X,menu->Y,menu->GetScaledWidth(true),menu->GetScaledHeight(true));
    }

    private void DrawFriendSearch()
    {
        if (!config.FriendSearch) return;
        if (objects.LocalPlayer == null)
        {
            friendQuery = "";
            friendTerms = [];
            return;
        }
        var window = Visible("FriendList");
        var list = InfoProxyFriendList.Instance();
        if (window == null || !window->IsReady || list == null)
        {
            ClearFriendFilter();
            return;
        }
        // Some sorters update outside of the addon's refresh callbacks.
        if (friendTerms.Length != 0 && Environment.TickCount64 >= nextFriendCheck)
        {
            nextFriendCheck = Environment.TickCount64 + 200;
            CheckFriendOrder();
        }
        var view = ImGui.GetMainViewport();
        var width = Math.Min(23 * Unit, view.WorkSize.X);
        var height = ImGui.GetFrameHeight() + 2 * ImGui.GetStyle().WindowPadding.Y;
        var social = Visible("Social");
        if (social != null) window = social;
        var y = window->Y + window->GetScaledHeight(true);
        var origin = new Vector2(window->X, y + height > view.WorkSize.Y ? window->Y - height : y);
        var size = new Vector2(width,height);
        origin = Vector2.Clamp(origin,Vector2.Zero,Vector2.Max(Vector2.Zero,view.WorkSize-size));
        // Native menus render below ImGui. Omit the window and its hit area,
        // keeping the active filter and online-first order checks running.
        if (CoversFriendSearch("ContextMenu",1,origin,size) ||
            CoversFriendSearch("ContextSubMenu",1,origin,size) ||
            CoversFriendSearch("ContextMenu",2,origin,size)) return;
        ImGui.SetNextWindowPos(view.Pos + origin);
        ImGui.SetNextWindowSize(size);
        var visible = ImGui.Begin("##UtilityFriendSearch", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
        try
        {
            if (!visible) return;
            ImGui.SetNextItemWidth(-ImGui.CalcTextSize("Clear").X - 2*ImGui.GetStyle().FramePadding.X - ImGui.GetStyle().ItemSpacing.X);
            var change = ImGui.InputTextWithHint("##friendFilter","Name or home world",ref friendQuery,90);
            Tooltip("Combine name and world, for example Keen Omega.");
            ImGui.SameLine();
            if (CommandStyle.Button(Palette,"Clear")) { ClearFriendFilter(); return; }
            if (!change) return;
            var timer = WorkSample.Start();
            friendTerms = friendQuery.Split([' ', '@'],StringSplitOptions.RemoveEmptyEntries);
            list->ApplyFilters();
            activity.Record("Friends List filters",timer,true);
        }
        finally { ImGui.End(); }
    }

    private void FilterFriends(InfoProxyCommonList* list)
    {
        var original = friendHook!.Original;
        if (filteringFriends || !config.FriendSearch || friendTerms.Length == 0 || list == null ||
            list != (InfoProxyCommonList*)InfoProxyFriendList.Instance())
        {
            original(list);
            return;
        }

        // Only use temporary display groups during the native filter pass. Never
        // change saved groups or call the game's group assignment operation.
        var group = list->FilterGroup;
        var saved = new Dictionary<ulong,uint>();
        filteringFriends = true;
        try
        {
            try
            {
                var worlds = data.GetExcelSheet<World>();
                var count = list->GetEntryCount();
                for (uint i = 0; i < count && i < 400; i++)
                {
                    var entry = list->GetEntry(i);
                    if (entry == null || entry->ContentId == 0) continue;
                    var world = worlds.GetRowOrDefault(entry->HomeWorld)?.Name.ExtractText() ?? "";
                    var match = (group == InfoProxyCommonList.DisplayGroup.All || entry->Group == group)
                        && ExtraRules.MatchesFriend(friendTerms,entry->NameString,world);
                    saved[entry->ContentId] = entry->ExtraFlags;
                    entry->ExtraFlags = (entry->ExtraFlags & 0xFF00FFFFu) | (match ? 0u : 1u << 16);
                }
                list->FilterGroup = InfoProxyCommonList.DisplayGroup.None;
            }
            catch { Restore(); }
            original(list);
        }
        finally
        {
            try
            {
                Restore();
                filteredGroup = group;
                filteredCount = ReadFriendRows(list,filteredRows);
                var numbers = FriendListNumberArray.Instance();
                displayedCount = numbers == null ? 0 : numbers->FriendCountInGroup;
            }
            finally { filteringFriends = false; }
        }

        void Restore()
        {
            list->FilterGroup = group;
            var count = Math.Min(400u,list->GetEntryCount());
            for (uint i = 0; i < count; i++)
            {
                var entry = list->GetEntry(i);
                if (entry != null && saved.TryGetValue(entry->ContentId,out var flags))
                    entry->ExtraFlags = (entry->ExtraFlags & 0xFF00FFFFu) | (flags & 0x00FF0000u);
            }
        }
    }
}
