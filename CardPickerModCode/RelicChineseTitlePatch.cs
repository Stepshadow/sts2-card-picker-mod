using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace CardPickerMod.CardPickerModCode;

[HarmonyPatch(
    typeof(RelicPickerCatalog),
    nameof(RelicPickerCatalog.GetTitle)
)]
internal static class RelicChineseTitlePatch
{
    [HarmonyPostfix]
    private static void Postfix(
        RelicModel relic,
        ref string __result
    )
    {
        try
        {
            // 使用游戏当前语言的本地化文本。
            // 游戏语言为简体中文时，这里会返回中文遗物名。
            string localizedTitle =
                relic.Title.GetFormattedText();

            if (!string.IsNullOrWhiteSpace(localizedTitle))
            {
                __result = localizedTitle;
            }
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Relic Chinese title failed: " + e
            );
        }
    }
}