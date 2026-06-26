using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace CardPickerMod.CardPickerModCode;

[HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
internal static class CombatPotionReplacementPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        RewardsSet __instance,
        AbstractRoom room
    )
    {
        PotionPickerRuntime.TryInjectCombatPotion(
            __instance,
            room
        );
    }
}

[HarmonyPatch(
    typeof(RewardsSetSynchronizer),
    nameof(RewardsSetSynchronizer.SelectLocalReward)
)]
internal static class ClientOnlyCombatPotionSyncPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        RewardsSetSynchronizer __instance,
        Reward reward,
        ref Task<bool> __result
    )
    {
        if (
            reward is not ClientOnlyInjectedPotionReward
            injectedPotionReward
        )
        {
            return true;
        }

        if (
            !PotionPickerRuntime.CanSyncInjectedPotion(
                injectedPotionReward
            )
        )
        {
            return true;
        }

        if (
            !PotionPickerRuntime.TryBeginInjectedPotionSync(
                injectedPotionReward
            )
        )
        {
            __result = Task.FromResult(false);
            return false;
        }

        __result = PotionPickerRuntime
            .TakeInjectedPotionAndSyncAsync(
                __instance,
                injectedPotionReward
            );

        return false;
    }
}

[HarmonyPatch(
    typeof(MerchantInventory),
    nameof(MerchantInventory.CreateForNormalMerchant)
)]
internal static class ShopCardAndPotionReplacementPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        MerchantInventory __result,
        Player player
    )
    {
        ShopMarkedItemRuntime.TryReplaceFirstShopCard(
            __result,
            player
        );

        PotionPickerRuntime.TryReplaceFirstShopPotion(
            __result,
            player
        );
    }
}

internal static class ShopMarkedItemRuntime
{
    public static void TryReplaceFirstShopCard(
        MerchantInventory inventory,
        Player player
    )
    {
        if (!LocalContext.IsMe(player))
        {
            return;
        }

        string? selectedId = CardPickerState.SelectedCardId;

        if (string.IsNullOrWhiteSpace(selectedId))
        {
            return;
        }

        CardModel? canonicalCard = ModelDb.AllCards.FirstOrDefault(
            card => card.Id.Entry == selectedId
        );

        if (canonicalCard == null)
        {
            OverlayBootstrap.Trace(
                "Shop card replacement failed: card not found: " +
                selectedId
            );

            return;
        }

        MerchantCardEntry? targetEntry = inventory.CardEntries
            .FirstOrDefault(entry => entry.IsStocked);

        if (targetEntry == null)
        {
            OverlayBootstrap.Trace(
                "Shop card replacement failed: no stocked card entry"
            );

            return;
        }

        try
        {
            CardModel targetCard = player.RunState.CreateCard(
                canonicalCard,
                player
            );

            if (
                CardPickerState.SelectedCardUpgraded &&
                targetCard.IsUpgradable
            )
            {
                CardUpgradeHelper.TryUpgrade(targetCard);
            }

            CardCreationResult creationResult =
                new CardCreationResult(targetCard);

            if (
                !MerchantEntryReflection.TrySetMerchantCard(
                    targetEntry,
                    creationResult
                )
            )
            {
                return;
            }

            CardPickerState.ClearCard();

            OverlayBootstrap.Trace(
                "Shop card replaced: " +
                targetCard.Id.Entry +
                ", upgraded=" +
                targetCard.IsUpgraded
            );
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Shop card replacement error: " + e
            );
        }
    }
}

internal static class PotionPickerRuntime
{
    private static readonly HashSet<ClientOnlyInjectedPotionReward>
        RunningInjectedPotionRewards = new();

    public static void TryInjectCombatPotion(
        RewardsSet rewardsSet,
        AbstractRoom room
    )
    {
        if (!LocalContext.IsMe(rewardsSet.Player))
        {
            return;
        }

        if (
            room.RoomType != RoomType.Monster &&
            room.RoomType != RoomType.Elite
        )
        {
            return;
        }

        if (
            !TryGetSelectedPotion(
                out PotionModel? canonicalPotion
            ) ||
            canonicalPotion == null
        )
        {
            return;
        }

        try
        {
            if (IsSingleplayerOrFakeMultiplayer())
            {
                InjectSingleplayerPotion(
                    rewardsSet,
                    canonicalPotion
                );
            }
            else
            {
                InjectClientOnlyMultiplayerPotion(
                    rewardsSet,
                    canonicalPotion
                );
            }

            CardPickerState.ClearPotion();
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Combat potion injection error: " + e
            );
        }
    }

    public static bool CanSyncInjectedPotion(
        ClientOnlyInjectedPotionReward reward
    )
    {
        if (IsSingleplayerOrFakeMultiplayer())
        {
            return false;
        }

        return LocalContext.IsMe(reward.Player);
    }

    public static bool TryBeginInjectedPotionSync(
        ClientOnlyInjectedPotionReward reward
    )
    {
        return RunningInjectedPotionRewards.Add(reward);
    }

    public static async Task<bool> TakeInjectedPotionAndSyncAsync(
        RewardsSetSynchronizer synchronizer,
        ClientOnlyInjectedPotionReward reward
    )
    {
        bool succeeded = false;

        try
        {
            RunManager? runManager = RunManager.Instance;

            if (runManager == null)
            {
                OverlayBootstrap.Trace(
                    "Client potion sync failed: RunManager missing"
                );

                return false;
            }

            PotionModel targetPotion = reward.Potion;

            var procureResult = await PotionCmd.TryToProcure(
                targetPotion,
                reward.Player,
                -1
            );

            PotionModel? obtainedPotion = procureResult.potion;

            if (
                !procureResult.success ||
                obtainedPotion == null
            )
            {
                OverlayBootstrap.Trace(
                    "Client potion sync failed: potion inventory full or potion forbidden"
                );

                return false;
            }

            // 只有在目标药水真的进入背包后，才跳过剩余奖励。
            synchronizer.SkipLocalRewardsSet();

            // 原版具体药水同步：
            // 其他端会把这瓶药水加入发送者，也就是客机的药水栏。
            runManager.RewardSynchronizer.SyncLocalObtainedPotion(
                obtainedPotion
            );

            OverlayBootstrap.Trace(
                "Client combat potion synced: " +
                obtainedPotion.Id.Entry
            );

            succeeded = true;
            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Client potion sync error: " + e
            );

            return false;
        }
        finally
        {
            RunningInjectedPotionRewards.Remove(reward);

            if (succeeded)
            {
                OverlayBootstrap.Trace(
                    "Client potion reward completed"
                );
            }
        }
    }

    public static void TryReplaceFirstShopPotion(
        MerchantInventory inventory,
        Player player
    )
    {
        if (!LocalContext.IsMe(player))
        {
            return;
        }

        if (
            !TryGetSelectedPotion(
                out PotionModel? canonicalPotion
            ) ||
            canonicalPotion == null
        )
        {
            return;
        }

        MerchantPotionEntry? targetEntry = inventory.PotionEntries
            .FirstOrDefault(entry => entry.IsStocked);

        if (targetEntry == null)
        {
            OverlayBootstrap.Trace(
                "Shop potion replacement failed: no stocked potion entry"
            );

            return;
        }

        try
        {
            PotionModel targetPotion =
                canonicalPotion.ToMutable();

            if (
                !MerchantEntryReflection.TrySetMerchantPotion(
                    targetEntry,
                    targetPotion
                )
            )
            {
                return;
            }

            CardPickerState.ClearPotion();

            OverlayBootstrap.Trace(
                "Shop potion replaced: " +
                targetPotion.Id.Entry
            );
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Shop potion replacement error: " + e
            );
        }
    }

    private static void InjectSingleplayerPotion(
        RewardsSet rewardsSet,
        PotionModel canonicalPotion
    )
    {
        PotionReward forcedReward = new PotionReward(
            canonicalPotion.ToMutable(),
            rewardsSet.Player
        );

        PotionReward? existingReward = rewardsSet.Rewards
            .OfType<PotionReward>()
            .FirstOrDefault();

        if (existingReward == null)
        {
            rewardsSet.Rewards.Add(forcedReward);
        }
        else
        {
            int index = rewardsSet.Rewards.IndexOf(
                existingReward
            );

            rewardsSet.Rewards[index] = forcedReward;
        }

        OverlayBootstrap.Trace(
            "Singleplayer combat potion injected: " +
            canonicalPotion.Id.Entry
        );
    }

    private static void InjectClientOnlyMultiplayerPotion(
        RewardsSet rewardsSet,
        PotionModel canonicalPotion
    )
    {
        PotionReward? existingReward = rewardsSet.Rewards
            .OfType<PotionReward>()
            .FirstOrDefault();

        if (existingReward != null)
        {
            int index = rewardsSet.Rewards.IndexOf(
                existingReward
            );

            ClientOnlyInjectedPotionReward replacement =
                new ClientOnlyInjectedPotionReward(
                    canonicalPotion.ToMutable(),
                    rewardsSet.Player,
                    existingReward.RewardsSetIndex
                );

            // 原本就有药水时，保持相同槽位和相同排序位置，
            // 不会影响金币、卡牌、遗物的奖励索引。
            rewardsSet.Rewards[index] = replacement;

            OverlayBootstrap.Trace(
                "Client combat potion replaced original potion slot: " +
                canonicalPotion.Id.Entry
            );

            return;
        }

        ClientOnlyInjectedPotionReward appendedReward =
            new ClientOnlyInjectedPotionReward(
                canonicalPotion.ToMutable(),
                rewardsSet.Player,
                int.MaxValue
            );

        // 原本没药水时，将目标药水放在奖励页最后。
        // 前面原版奖励的索引不会变化，可以先正常领取。
        rewardsSet.Rewards.Add(appendedReward);

        OverlayBootstrap.Trace(
            "Client combat potion appended at reward page end: " +
            canonicalPotion.Id.Entry
        );
    }

    private static bool TryGetSelectedPotion(
        out PotionModel? potion
    )
    {
        potion = null;

        string? selectedId = CardPickerState.SelectedPotionId;

        if (string.IsNullOrWhiteSpace(selectedId))
        {
            return false;
        }

        return PotionPickerCatalog.TryGetByEntry(
            selectedId,
            out potion
        );
    }

    private static bool IsSingleplayerOrFakeMultiplayer()
    {
        RunManager? runManager = RunManager.Instance;

        return runManager == null ||
            runManager.IsSingleplayerOrFakeMultiplayer;
    }
}

// 真实多人客机单装时使用的本地奖励。
// 被点击后不会发送奖励索引，而是改为：
// 跳过剩余奖励 + 同步获得具体目标药水。
internal sealed class ClientOnlyInjectedPotionReward : PotionReward
{
    private readonly int _rewardsSetIndex;

    public ClientOnlyInjectedPotionReward(
        PotionModel potion,
        Player player,
        int rewardsSetIndex
    )
        : base(potion, player)
    {
        _rewardsSetIndex = rewardsSetIndex;
    }

    public override int RewardsSetIndex
    {
        get
        {
            return _rewardsSetIndex;
        }
    }

    // SkipLocalRewardsSet 执行时，本地不把目标药水记成“跳过”。
    public override void OnSkipped()
    {
    }
}

internal static class MerchantEntryReflection
{
    private static readonly MethodInfo? MerchantCardCreationResultSetter =
        typeof(MerchantCardEntry)
            .GetProperty(
                "CreationResult",
                BindingFlags.Instance |
                BindingFlags.Public
            )
            ?.GetSetMethod(true);

    private static readonly MethodInfo? MerchantPotionModelSetter =
        typeof(MerchantPotionEntry)
            .GetProperty(
                "Model",
                BindingFlags.Instance |
                BindingFlags.Public
            )
            ?.GetSetMethod(true);

    public static bool TrySetMerchantCard(
        MerchantCardEntry entry,
        CardCreationResult creationResult
    )
    {
        if (MerchantCardCreationResultSetter == null)
        {
            OverlayBootstrap.Trace(
                "Shop card replacement failed: CreationResult setter not found"
            );

            return false;
        }

        try
        {
            MerchantCardCreationResultSetter.Invoke(
                entry,
                new object[] { creationResult }
            );

            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Shop card setter error: " + e
            );

            return false;
        }
    }

    public static bool TrySetMerchantPotion(
        MerchantPotionEntry entry,
        PotionModel potion
    )
    {
        if (MerchantPotionModelSetter == null)
        {
            OverlayBootstrap.Trace(
                "Shop potion replacement failed: Model setter not found"
            );

            return false;
        }

        try
        {
            MerchantPotionModelSetter.Invoke(
                entry,
                new object[] { potion }
            );

            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Shop potion setter error: " + e
            );

            return false;
        }
    }
}

internal static class PotionPickerCatalog
{
    private static List<PotionModel>? _cachedPotions;

    public static IReadOnlyList<PotionModel> GetAllPotions()
    {
        if (
            _cachedPotions != null &&
            _cachedPotions.Count > 0
        )
        {
            return _cachedPotions;
        }

        Dictionary<string, PotionModel> result = new();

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
                AddPossiblePotions(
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
                AddPossiblePotions(
                    field.GetValue(null),
                    result
                );
            }
            catch
            {
            }
        }

        List<PotionModel> potions = result.Values
            .OrderBy(
                GetTitle,
                StringComparer.OrdinalIgnoreCase
            )
            .ToList();

        if (potions.Count > 0)
        {
            _cachedPotions = potions;
        }

        return potions;
    }

    public static bool TryGetByEntry(
        string entry,
        out PotionModel? potion
    )
    {
        potion = GetAllPotions().FirstOrDefault(
            item => item.Id.Entry == entry
        );

        return potion != null;
    }

    public static string GetTitle(PotionModel potion)
    {
        try
        {
            string title = potion.Title.GetFormattedText();

            if (!string.IsNullOrWhiteSpace(title))
            {
                return title;
            }
        }
        catch
        {
        }

        string? fallback = Convert.ToString(potion.Title);

        return string.IsNullOrWhiteSpace(fallback)
            ? potion.Id.Entry
            : fallback;
    }

    public static Texture2D? TryGetIcon(PotionModel potion)
    {
        string[] propertyNames =
        {
            "BigIcon",
            "LargeIcon",
            "Icon",
            "Texture"
        };

        foreach (string propertyName in propertyNames)
        {
            try
            {
                PropertyInfo? property = potion.GetType().GetProperty(
                    propertyName,
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.NonPublic
                );

                if (
                    property != null &&
                    property.GetValue(potion) is Texture2D texture
                )
                {
                    return texture;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static void AddPossiblePotions(
        object? source,
        Dictionary<string, PotionModel> result
    )
    {
        if (source == null || source is string)
        {
            return;
        }

        if (source is PotionModel potion)
        {
            result[potion.Id.Entry] = potion;
            return;
        }

        if (source is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                AddPotionCandidate(entry.Value, result);
            }

            return;
        }

        if (source is not IEnumerable enumerable)
        {
            return;
        }

        foreach (object? item in enumerable)
        {
            AddPotionCandidate(item, result);
        }
    }

    private static void AddPotionCandidate(
        object? candidate,
        Dictionary<string, PotionModel> result
    )
    {
        if (candidate is PotionModel potion)
        {
            result[potion.Id.Entry] = potion;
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
                valueProperty.GetValue(candidate) is PotionModel valuePotion
            )
            {
                result[valuePotion.Id.Entry] = valuePotion;
            }
        }
        catch
        {
        }
    }
}