using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;

namespace FCCommands;

public sealed unsafe partial class Plugin
{
    private Hook<InfoProxyCommonList.Delegates.ApplyFilters>? friendHook;
    private string friendQuery = "";
    private string[] friendTerms = [];
    private bool filteringFriends;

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
        var view = ImGui.GetMainViewport();
        var width = Math.Min(23 * Unit, view.WorkSize.X);
        var height = ImGui.GetFrameHeight() + 2 * ImGui.GetStyle().WindowPadding.Y;
        var social = Visible("Social");
        if (social != null) window = social;
        var y = window->Y + window->GetScaledHeight(true);
        var origin = new Vector2(window->X, y + height > view.WorkSize.Y ? window->Y - height : y);
        ImGui.SetNextWindowPos(view.Pos + Vector2.Clamp(origin,Vector2.Zero,Vector2.Max(Vector2.Zero,view.WorkSize-new Vector2(width,height))));
        ImGui.SetNextWindowSize(new Vector2(width,height));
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
        finally { Restore(); filteringFriends = false; }

        void Restore()
        {
            list->FilterGroup = group;
            foreach (var (id, flags) in saved)
            {
                var entry = list->GetEntryByContentId(id);
                if (entry != null) entry->ExtraFlags = flags;
            }
        }
    }
}
