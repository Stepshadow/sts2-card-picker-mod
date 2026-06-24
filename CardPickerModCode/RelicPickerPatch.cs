using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace CardPickerMod.CardPickerModCode;

// 只给精英房生成出的 RelicReward 打标。
// 宝箱 TreasureRoom 不会进入这里。
[HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
internal static class EliteRelicRewardMarkerPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        RewardsSet __instance,
        AbstractRoom room
    )
    {
        if (room.RoomType != RoomType.Elite)
        {
            return;
        }

        foreach (RelicReward relicReward in __instance.Rewards.OfType<RelicReward>())
        {
            RelicPickerRuntime.MarkEliteReward(relicReward);
        }
    }
}

// 单人模式：直接把精英奖励遗物换成目标遗物。
[HarmonyPatch(typeof(RelicReward), nameof(RelicReward.Populate))]
internal static class SingleplayerEliteRelicReplacementPatch
{
    [HarmonyPrefix]
    private static bool Prefix(RelicReward __instance)
    {
        if (
            !RelicPickerRuntime.TryGetSingleplayerEliteReplacement(
                __instance,
                out RelicModel? replacement
            ) ||
            replacement == null
        )
        {
            return true;
        }

        if (!RelicPickerReflection.TrySetRewardRelic(__instance, replacement))
        {
            return true;
        }

        CardPickerState.ClearRelic();

        OverlayBootstrap.Trace(
            "Singleplayer elite relic replaced: " +
            replacement.Id.Entry
        );

        return false;
    }
}

// 客机单装真实多人：
// 点击精英遗物时跳过原奖励，再用原版 RewardSynchronizer
// 把目标遗物同步为“该客机获得”。
[HarmonyPatch(
    typeof(RewardsSetSynchronizer),
    nameof(RewardsSetSynchronizer.SelectLocalReward)
)]
internal static class ClientOnlyEliteRelicSyncPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        RewardsSetSynchronizer __instance,
        Reward reward,
        ref Task<bool> __result
    )
    {
        if (reward is not RelicReward relicReward)
        {
            return true;
        }

        if (!RelicPickerRuntime.CanClientSyncEliteRelic(relicReward))
        {
            return true;
        }

        if (
            !RelicPickerRuntime.TryBeginClientRelicSync(
                relicReward,
                out ClientRelicChoice choice
            )
        )
        {
            __result = Task.FromResult(false);
            return false;
        }

        __result = GiveSelectedRelicAsync(
            __instance,
            relicReward,
            choice
        );

        return false;
    }

    private static async Task<bool> GiveSelectedRelicAsync(
        RewardsSetSynchronizer synchronizer,
        RelicReward reward,
        ClientRelicChoice choice
    )
    {
        bool succeeded = false;

        try
        {
            RunManager? runManager = RunManager.Instance;

            if (runManager == null)
            {
                OverlayBootstrap.Trace(
                    "Client relic sync failed: RunManager missing"
                );

                return false;
            }

            if (
                !RelicPickerCatalog.TryGetByEntry(
                    choice.RelicId,
                    out RelicModel? canonicalRelic
                ) ||
                canonicalRelic == null
            )
            {
                OverlayBootstrap.Trace(
                    "Client relic sync failed: relic not found: " +
                    choice.RelicId
                );

                return false;
            }

            // 让所有端跳过原来的精英遗物奖励。
            // 所以点击遗物前，先领完金币、药水、卡牌等奖励。
            synchronizer.SkipLocalRewardsSet();

            RelicModel obtainedRelic = await RelicCmd.Obtain(
                canonicalRelic.ToMutable(),
                reward.Player,
                -1
            );

            // 原版多人同步：其他端把该遗物加入发送者的遗物栏。
            runManager.RewardSynchronizer.SyncLocalObtainedRelic(
                obtainedRelic
            );

            CardPickerState.ClearRelic();

            OverlayBootstrap.Trace(
                "Client elite relic synced: " +
                obtainedRelic.Id.Entry
            );

            succeeded = true;
            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Client elite relic sync error: " + e
            );

            return false;
        }
        finally
        {
            RelicPickerRuntime.FinishClientRelicSync(
                reward,
                succeeded
            );
        }
    }
}

// 商店创建完成后，替换第一个遗物槽位。
// 原版 MerchantRelicEntry 的购买、扣钱、补货、同步逻辑继续照常运行。
[HarmonyPatch(
    typeof(MerchantInventory),
    nameof(MerchantInventory.CreateForNormalMerchant)
)]
internal static class MerchantRelicReplacementPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        MerchantInventory __result,
        Player player
    )
    {
        RelicPickerRuntime.TryReplaceFirstShopRelic(
            __result,
            player
        );
    }
}

internal static class RelicPickerRuntime
{
    private static readonly HashSet<RelicReward> EliteRewards = new();

    private static readonly HashSet<RelicReward> ClientSyncRunning = new();

    public static void MarkEliteReward(RelicReward reward)
    {
        EliteRewards.Add(reward);

        OverlayBootstrap.Trace(
            "Elite relic reward marked"
        );
    }

    public static bool TryGetSingleplayerEliteReplacement(
        RelicReward reward,
        out RelicModel? replacement
    )
    {
        replacement = null;

        if (!EliteRewards.Contains(reward))
        {
            return false;
        }

        RunManager? runManager = RunManager.Instance;

        if (
            runManager != null &&
            !runManager.IsSingleplayerOrFakeMultiplayer
        )
        {
            return false;
        }

        if (!LocalContext.IsMe(reward.Player))
        {
            return false;
        }

        if (
            !TryGetSelectedRelic(
                out RelicModel? canonicalRelic
            ) ||
            canonicalRelic == null
        )
        {
            return false;
        }

        replacement = canonicalRelic.ToMutable();

        return true;
    }

    public static bool CanClientSyncEliteRelic(
        RelicReward reward
    )
    {
        RunManager? runManager = RunManager.Instance;

        if (runManager == null)
        {
            return false;
        }

        if (runManager.IsSingleplayerOrFakeMultiplayer)
        {
            return false;
        }

        if (!LocalContext.IsMe(reward.Player))
        {
            return false;
        }

        if (!EliteRewards.Contains(reward))
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(
            CardPickerState.SelectedRelicId
        );
    }

    public static bool TryBeginClientRelicSync(
        RelicReward reward,
        out ClientRelicChoice choice
    )
    {
        choice = default!;

        string? relicId = CardPickerState.SelectedRelicId;

        if (string.IsNullOrWhiteSpace(relicId))
        {
            return false;
        }

        if (!ClientSyncRunning.Add(reward))
        {
            return false;
        }

        choice = new ClientRelicChoice(relicId);

        return true;
    }

    public static void FinishClientRelicSync(
        RelicReward reward,
        bool succeeded
    )
    {
        ClientSyncRunning.Remove(reward);

        if (succeeded)
        {
            EliteRewards.Remove(reward);
        }
    }

    public static void TryReplaceFirstShopRelic(
        MerchantInventory inventory,
        Player player
    )
    {
        if (!LocalContext.IsMe(player))
        {
            return;
        }

        if (
            !TryGetSelectedRelic(
                out RelicModel? canonicalRelic
            ) ||
            canonicalRelic == null
        )
        {
            return;
        }

        MerchantRelicEntry? targetEntry = inventory.RelicEntries
            .FirstOrDefault(entry => entry.IsStocked);

        if (targetEntry == null)
        {
            OverlayBootstrap.Trace(
                "Shop relic replacement failed: no stocked relic entry"
            );

            return;
        }

        RelicModel targetRelic = canonicalRelic.ToMutable();

        if (
            !RelicPickerReflection.TrySetMerchantRelic(
                targetEntry,
                targetRelic
            )
        )
        {
            return;
        }

        CardPickerState.ClearRelic();

        OverlayBootstrap.Trace(
            "Shop first relic replaced: " +
            targetRelic.Id.Entry
        );
    }

    private static bool TryGetSelectedRelic(
        out RelicModel? relic
    )
    {
        relic = null;

        string? relicId = CardPickerState.SelectedRelicId;

        if (string.IsNullOrWhiteSpace(relicId))
        {
            return false;
        }

        return RelicPickerCatalog.TryGetByEntry(
            relicId,
            out relic
        );
    }
}

internal sealed class ClientRelicChoice
{
    public string RelicId { get; }

    public ClientRelicChoice(string relicId)
    {
        RelicId = relicId;
    }
}

internal static class RelicPickerReflection
{
    private static readonly FieldInfo? RewardRelicField =
        typeof(RelicReward).GetField(
            "_relic",
            BindingFlags.Instance |
            BindingFlags.NonPublic
        );

    private static readonly MethodInfo? MerchantSetModelMethod =
        typeof(MerchantRelicEntry).GetMethod(
            "SetModel",
            BindingFlags.Instance |
            BindingFlags.NonPublic,
            null,
            new[] { typeof(RelicModel) },
            null
        );

    public static bool TrySetRewardRelic(
        RelicReward reward,
        RelicModel relic
    )
    {
        if (RewardRelicField == null)
        {
            OverlayBootstrap.Trace(
                "Relic reward replacement failed: _relic field not found"
            );

            return false;
        }

        try
        {
            RewardRelicField.SetValue(reward, relic);
            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Relic reward replacement error: " + e
            );

            return false;
        }
    }

    public static bool TrySetMerchantRelic(
        MerchantRelicEntry entry,
        RelicModel relic
    )
    {
        if (MerchantSetModelMethod == null)
        {
            OverlayBootstrap.Trace(
                "Shop relic replacement failed: SetModel not found"
            );

            return false;
        }

        try
        {
            MerchantSetModelMethod.Invoke(
                entry,
                new object[] { relic }
            );

            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Shop relic replacement error: " + e
            );

            return false;
        }
    }
}

// 不依赖 ModelDb 是否公开提供 AllRelics。
// 运行时从 ModelDb 的静态集合里找出所有 RelicModel。
internal static class RelicPickerCatalog
{
    private static List<RelicModel>? _cachedRelics;

    public static IReadOnlyList<RelicModel> GetAllRelics()
    {
        if (
            _cachedRelics != null &&
            _cachedRelics.Count > 0
        )
        {
            return _cachedRelics;
        }

        Dictionary<string, RelicModel> result = new();

        BindingFlags flags =
            BindingFlags.Static |
            BindingFlags.Public |
            BindingFlags.NonPublic;

        foreach (
            PropertyInfo property in typeof(ModelDb).GetProperties(flags)
        )
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            try
            {
                AddPossibleRelics(
                    property.GetValue(null),
                    result
                );
            }
            catch
            {
            }
        }

        foreach (
            FieldInfo field in typeof(ModelDb).GetFields(flags)
        )
        {
            try
            {
                AddPossibleRelics(
                    field.GetValue(null),
                    result
                );
            }
            catch
            {
            }
        }

        List<RelicModel> relics = result.Values
            .OrderBy(GetTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (relics.Count > 0)
        {
            _cachedRelics = relics;
        }

        return relics;
    }

    public static bool TryGetByEntry(
        string entry,
        out RelicModel? relic
    )
    {
        relic = GetAllRelics().FirstOrDefault(
            item => item.Id.Entry == entry
        );

        return relic != null;
    }

    public static string GetTitle(RelicModel relic)
    {
        string? title = Convert.ToString(relic.Title);

        if (string.IsNullOrWhiteSpace(title))
        {
            return relic.Id.Entry;
        }

        return title;
    }

    private static void AddPossibleRelics(
        object? source,
        Dictionary<string, RelicModel> result
    )
    {
        if (source == null || source is string)
        {
            return;
        }

        if (source is RelicModel relic)
        {
            result[relic.Id.Entry] = relic;
            return;
        }

        if (source is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                AddRelicCandidate(entry.Value, result);
            }

            return;
        }

        if (source is not IEnumerable enumerable)
        {
            return;
        }

        foreach (object? item in enumerable)
        {
            AddRelicCandidate(item, result);
        }
    }

    private static void AddRelicCandidate(
        object? candidate,
        Dictionary<string, RelicModel> result
    )
    {
        if (candidate is RelicModel relic)
        {
            result[relic.Id.Entry] = relic;
            return;
        }

        if (candidate == null)
        {
            return;
        }

        try
        {
            PropertyInfo? valueProperty =
                candidate.GetType().GetProperty(
                    "Value",
                    BindingFlags.Instance |
                    BindingFlags.Public
                );

            if (
                valueProperty != null &&
                valueProperty.GetIndexParameters().Length == 0 &&
                valueProperty.GetValue(candidate) is RelicModel valueRelic
            )
            {
                result[valueRelic.Id.Entry] = valueRelic;
            }
        }
        catch
        {
        }
    }
}