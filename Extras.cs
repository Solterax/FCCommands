using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace FCCommands;

public sealed partial class Config
{
    public bool FriendSearch { get; set; }
    public bool Objectives { get; set; }
    public bool TrackedOnly { get; set; }
    public bool ObjectiveDistance { get; set; } = true;
    public bool ObjectiveNames { get; set; } = true;
    public int ObjectiveRange { get; set; } = 50;
    public bool SkipNpcPurchases { get; set; }
    public bool Mismatch { get; set; }
    public bool VeryEasy { get; set; }
    public bool ShowCaution { get; set; }
    public bool SkipPlayerAnimations { get; set; }
    public bool SkipEmote { get; set; }
    public bool SkipFade { get; set; }
    public bool SkipTurn { get; set; }
}

public sealed unsafe partial class Plugin
{
    private readonly IClientState client;
    private readonly ICondition conditions;
    private readonly ISigScanner scanner;
    private bool cinematic => conditions[ConditionFlag.WatchingCutscene] || conditions[ConditionFlag.WatchingCutscene78] ||
        conditions[ConditionFlag.OccupiedInCutSceneEvent];
    private bool loading => conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51];
    private ushort difficultySeen, warningSeen;
    private (nint Address, ushort Id, ushort Shop) warningCheck;
    private static readonly string[] Shops = ["Shop","ShopExchangeItem","ShopExchangeCurrency","InclusionShop","GrandCompanyExchange","ShopExchangeItemDialog"];

    private void UpdateExtras()
    {
        if (config.VeryEasy) SelectDifficulty();
        if (config.SkipNpcPurchases) ConfirmNpcPurchase();
        if (config.Mismatch) AcceptMismatch();
        else warningCheck = default;
    }

    private void SelectDifficulty()
    {
        var window = Visible("DifficultySelectYesNo");
        if (window == null || !window->IsReady) { difficultySeen = 0; return; }
        if (difficultySeen == window->Id) return;
        var timer = WorkSample.Start();
        var expected = new[] { Text(5665), Text(5666), Text(5667) };
        // The retry window can also show two resume-point buttons. Only
        // consider its three difficulty buttons and their own click events.
        var labels = new string[3];
        for (int i = 0; i < 3; i++)
        {
            var node = window->GetNodeById((uint)(5+i));
            if (node == null || !node->IsVisible()) return;
            for (var parent = node->ParentNode; parent != null; parent = parent->ParentNode)
                if (!parent->IsVisible()) return;
            var radio = node->GetAsAtkComponentRadioButton();
            if (radio == null || !radio->IsEnabled) return;
            labels[i] = NodeText(radio->ButtonTextNode);
        }
        if (!ExtraRules.DifficultyOffered(labels,expected)) return;
        var target = window->GetNodeById(7);
        var button = target->GetAsAtkComponentRadioButton();
        difficultySeen = window->Id;
        if (button->IsSelected) return;
        for (var e = target->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ButtonClick || e->Param != 0x42 || e->Listener != (AtkEventListener*)window) continue;
            var copy = *e;
            AtkEventData payload = default;
            button->SetChecked(true);
            window->ReceiveEvent(AtkEventType.ButtonClick,(int)copy.Param,&copy,&payload);
            activity.Record("Very Easy selections",timer,window->Param == 2 && button->IsSelected);
            return;
        }
    }

    private void AcceptMismatch()
    {
        var window = Visible("SelectYesno");
        if (window == null || !window->IsReady) { warningSeen = 0; warningCheck = default; return; }
        if (warningSeen == window->Id || pending != null || loading || cinematic) return;
        var dialog = (AddonSelectYesno*)window;
        if (dialog->PromptText == null || dialog->YesButton == null || dialog->YesButton->OwnerNode == null ||
            !dialog->YesButton->OwnerNode->IsVisible()) return;
        foreach (var shop in Shops)
        {
            var owner = Visible(shop);
            if (owner == null || !owner->IsReady) continue;
            // A gil shop can route its confirmation through another UI owner.
            if (!ExtraRules.ShopOwner(window->ParentId,window->HostId,owner->Id,
                    shop == "Shop" && RowCount(owner) > 0)) continue;
            var timer = WorkSample.Start();
            var prompt = NodeText(dialog->PromptText);
            if (!ExtraRules.TemporaryWarning(prompt,Text(1962),Text(11502),Text(2436))) return;
            var box = dialog->ConfirmCheckBox;
            var yes = dialog->YesButton;
            if (box != null && box->OwnerNode != null && box->OwnerNode->IsVisible())
            {
                if (!Rules.ContainsText(ConfirmationTexts(window,prompt),Text(11504))) return;
                if (warningCheck.Address == 0)
                {
                    if (!box->IsEnabled) return;
                    warningCheck = ((nint)window,window->Id,owner->Id);
                    TickConfirmation(window);
                    return;
                }
                // Recheck the shop and dialog after the game processes the checkbox.
                if (warningCheck.Shop != owner->Id ||
                    !Rules.CanConfirm(warningCheck.Address,warningCheck.Id,(nint)window,window->Id,
                        box->IsChecked,yes->OwnerNode->IsVisible(),yes->IsEnabled)) return;
            }
            else if (warningCheck.Address != 0 || !yes->IsEnabled) return;
            warningSeen = window->Id;
            window->FireCallbackInt(0);
            activity.Record("Equipment warning clicks",timer,true);
            return;
        }
    }
}
