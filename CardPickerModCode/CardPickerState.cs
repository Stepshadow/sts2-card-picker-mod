namespace CardPickerMod.CardPickerModCode;

internal static class CardPickerState
{
    public static string? SelectedCardId { get; set; }

    public static string? SelectedCardTitle { get; set; }

    public static bool SelectedCardUpgraded { get; set; }

    public static string? SelectedRelicId { get; set; }

    public static string? SelectedRelicTitle { get; set; }

    public static string? SelectedPotionId { get; set; }

    public static string? SelectedPotionTitle { get; set; }

    // 保留旧行为：现有卡牌补丁调用 Clear() 时，
    // 只清除卡牌标记，不影响遗物和药水标记。
    public static void Clear()
    {
        ClearCard();
    }

    public static void ClearCard()
    {
        SelectedCardId = null;
        SelectedCardTitle = null;
        SelectedCardUpgraded = false;
    }

    public static void ClearRelic()
    {
        SelectedRelicId = null;
        SelectedRelicTitle = null;
    }

    public static void ClearPotion()
    {
        SelectedPotionId = null;
        SelectedPotionTitle = null;
    }

    public static void ClearAll()
    {
        ClearCard();
        ClearRelic();
        ClearPotion();
    }
}
