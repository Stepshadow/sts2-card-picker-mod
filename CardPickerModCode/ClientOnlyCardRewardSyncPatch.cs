using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace CardPickerMod.CardPickerModCode;

[HarmonyPatch(
    typeof(RewardsSetSynchronizer),
    nameof(RewardsSetSynchronizer.SelectLocalReward)
)]
internal static class ClientOnlyCardRewardSyncPatch
{
    [HarmonyPrefix]
    private static bool Prefix(
        RewardsSetSynchronizer __instance,
        Reward reward,
        ref Task<bool> __result
    )
    {
        if (reward is not CardReward cardReward)
        {
            return true;
        }

        if (!ClientOnlyCardRewardState.CanHandle(cardReward))
        {
            return true;
        }

        if (
            !ClientOnlyCardRewardState.TryBegin(
                cardReward,
                out ClientOnlyCardChoice choice
            )
        )
        {
            __result = Task.FromResult(false);
            return false;
        }

        __result = TakeTargetCardInsteadAsync(
            __instance,
            cardReward,
            choice
        );

        return false;
    }

    private static async Task<bool> TakeTargetCardInsteadAsync(
        RewardsSetSynchronizer synchronizer,
        CardReward reward,
        ClientOnlyCardChoice choice
    )
    {
        bool succeeded = false;

        try
        {
            RunManager? runManager = RunManager.Instance;

            if (runManager == null)
            {
                OverlayBootstrap.Trace(
                    "Client-only card sync failed: RunManager missing"
                );

                return false;
            }

            CardModel? canonicalCard = ModelDb.AllCards.FirstOrDefault(
                card => card.Id.Entry == choice.CardId
            );

            if (canonicalCard == null)
            {
                OverlayBootstrap.Trace(
                    "Client-only card sync failed: card not found: " +
                    choice.CardId
                );

                return false;
            }

            CardModel targetCard = reward.Player.RunState.CreateCard(
                canonicalCard,
                reward.Player
            );

            if (choice.Upgraded)
            {
                CardUpgradeHelper.TryUpgrade(targetCard);
            }

            CardPileAddResult addResult = await CardPileCmd.Add(
                targetCard,
                PileType.Deck,
                CardPilePosition.Bottom,
                null,
                false
            );

            if (!addResult.success || addResult.cardAdded == null)
            {
                OverlayBootstrap.Trace(
                    "Client-only card sync failed: CardPileCmd.Add returned false"
                );

                return false;
            }

            CardModel obtainedCard = addResult.cardAdded;

            MapPointHistoryEntry? history =
                reward.Player.RunState.CurrentMapPointHistoryEntry;

            if (history != null)
            {
                history.GetEntry(reward.Player.NetId).CardChoices.Add(
                    new CardChoiceHistoryEntry(obtainedCard, true)
                );
            }

            // 原版跳过消息：
            // 房主也会跳过客机当前尚未领取的奖励。
            synchronizer.SkipLocalRewardsSet();

            // 原版“获得具体卡牌”消息：
            // 房主会把这张卡加入发送者，也就是客机的牌组。
            runManager.RewardSynchronizer.SyncLocalObtainedCard(
                obtainedCard
            );

            CardPickerState.Clear();

            OverlayBootstrap.Trace(
                "Client-only target card synced: " +
                obtainedCard.Id.Entry +
                ", upgraded=" +
                obtainedCard.IsUpgraded
            );

            succeeded = true;
            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Client-only card sync error: " + e
            );

            return false;
        }
        finally
        {
            ClientOnlyCardRewardState.Finish(
                reward,
                succeeded
            );
        }
    }
}

internal static class ClientOnlyCardRewardState
{
    private static readonly HashSet<CardReward> RunningRewards = new();

    public static bool CanHandle(CardReward reward)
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

        if (!reward.IsPopulated)
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(
            CardPickerState.SelectedCardId
        );
    }

    public static bool TryBegin(
        CardReward reward,
        out ClientOnlyCardChoice choice
    )
    {
        choice = default!;

        string? cardId = CardPickerState.SelectedCardId;

        if (string.IsNullOrWhiteSpace(cardId))
        {
            return false;
        }

        if (!RunningRewards.Add(reward))
        {
            return false;
        }

        choice = new ClientOnlyCardChoice(
            cardId,
            CardPickerState.SelectedCardUpgraded
        );

        return true;
    }

    public static void Finish(
        CardReward reward,
        bool succeeded
    )
    {
        RunningRewards.Remove(reward);

        if (!succeeded)
        {
            return;
        }
    }
}

internal sealed class ClientOnlyCardChoice
{
    public string CardId { get; }

    public bool Upgraded { get; }

    public ClientOnlyCardChoice(
        string cardId,
        bool upgraded
    )
    {
        CardId = cardId;
        Upgraded = upgraded;
    }
}