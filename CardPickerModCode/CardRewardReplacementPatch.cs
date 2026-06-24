using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;

namespace CardPickerMod.CardPickerModCode;

[HarmonyPatch(typeof(CardReward), nameof(CardReward.Populate))]
internal static class CardRewardPopulatePatch
{
    [HarmonyPrefix]
    private static void Prefix(CardReward __instance)
    {
        CardRewardReplacementState.Arm(__instance);
    }

    [HarmonyPostfix]
    private static void Postfix(CardReward __instance)
    {
        CardRewardReplacementState.Finish(__instance);
    }

    [HarmonyFinalizer]
    private static Exception? Finalizer(
        CardReward __instance,
        Exception? __exception
    )
    {
        if (__exception != null)
        {
            CardRewardReplacementState.Cancel(__instance);
        }

        return __exception;
    }
}

[HarmonyPatch]
internal static class FirstRewardCardFactoryPatch
{
    private static MethodBase TargetMethod()
    {
        MethodBase? method = typeof(CardFactory).GetMethod(
            "CreateForReward",
            BindingFlags.Static | BindingFlags.NonPublic,
            null,
            new[]
            {
                typeof(Player),
                typeof(IEnumerable<CardModel>),
                typeof(CardCreationOptions)
            },
            null
        );

        if (method == null)
        {
            throw new MissingMethodException(
                "Could not find CardFactory.CreateForReward(Player, IEnumerable<CardModel>, CardCreationOptions)."
            );
        }

        return method;
    }

    [HarmonyPrefix]
    private static bool Prefix(Player player, ref CardModel __result)
    {
        if (
            CardRewardReplacementState.TryCreateForcedRewardCard(
                player,
                out CardModel? forcedCard
            ) &&
            forcedCard != null
        )
        {
            __result = forcedCard;
            return false;
        }

        return true;
    }
}

internal static class CardRewardReplacementState
{
    private static bool _armed;
    private static bool _used;
    private static bool _upgradeRequested;
    private static bool _upgradeApplied;

    private static CardReward? _reward;
    private static Player? _rewardPlayer;
    private static CardModel? _selectedCanonicalCard;

    public static void Arm(CardReward reward)
    {
        ResetRuntimeState();

        if (reward.IsPopulated)
        {
            return;
        }

        // 真正多人时，不再改奖励列表。
        // 客机单装的逻辑交给 ClientOnlyCardRewardSyncPatch。
        if (!IsSingleplayerOrFakeMultiplayer())
        {
            return;
        }

        if (!LocalContext.IsMe(reward.Player))
        {
            return;
        }

        string? selectedId = CardPickerState.SelectedCardId;

        if (string.IsNullOrWhiteSpace(selectedId))
        {
            return;
        }

        try
        {
            CardModel? target = ModelDb.AllCards.FirstOrDefault(
                card => card.Id.Entry == selectedId
            );

            if (target == null)
            {
                OverlayBootstrap.Trace(
                    "Reward override failed: selected card not found: " +
                    selectedId
                );
                return;
            }

            _armed = true;
            _reward = reward;
            _rewardPlayer = reward.Player;
            _selectedCanonicalCard = target;

            _upgradeRequested =
                CardPickerState.SelectedCardUpgraded &&
                target.IsUpgradable;

            OverlayBootstrap.Trace(
                "Singleplayer reward override armed: " +
                target.Id.Entry +
                ", upgraded=" +
                _upgradeRequested
            );
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Reward override arm error: " + e
            );

            ResetRuntimeState();
        }
    }

    public static bool TryCreateForcedRewardCard(
        Player player,
        out CardModel? forcedCard
    )
    {
        forcedCard = null;

        if (
            !_armed ||
            _used ||
            _rewardPlayer == null ||
            _selectedCanonicalCard == null
        )
        {
            return false;
        }

        if (!ReferenceEquals(player, _rewardPlayer))
        {
            return false;
        }

        try
        {
            forcedCard = player.RunState.CreateCard(
                _selectedCanonicalCard,
                player
            );

            _upgradeApplied = false;

            if (_upgradeRequested)
            {
                _upgradeApplied =
                    CardUpgradeHelper.TryUpgrade(forcedCard);
            }

            _used = true;

            OverlayBootstrap.Trace(
                "Singleplayer first reward card created as: " +
                forcedCard.Id.Entry +
                ", upgraded=" +
                _upgradeApplied
            );

            return true;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Reward override create error: " + e
            );

            ResetRuntimeState();
            return false;
        }
    }

    public static void Finish(CardReward reward)
    {
        if (
            !_armed ||
            _reward == null ||
            !ReferenceEquals(reward, _reward)
        )
        {
            return;
        }

        if (_used && _selectedCanonicalCard != null)
        {
            OverlayBootstrap.Trace(
                "Singleplayer reward override completed: " +
                _selectedCanonicalCard.Id.Entry +
                ", upgraded=" +
                _upgradeApplied
            );

            CardPickerState.Clear();
        }
        else
        {
            OverlayBootstrap.Trace(
                "Reward override was armed but no reward card was replaced"
            );
        }

        ResetRuntimeState();
    }

    public static void Cancel(CardReward reward)
    {
        if (
            _reward != null &&
            ReferenceEquals(_reward, reward)
        )
        {
            ResetRuntimeState();
        }
    }

    private static bool IsSingleplayerOrFakeMultiplayer()
    {
        RunManager? runManager = RunManager.Instance;

        return runManager == null ||
            runManager.IsSingleplayerOrFakeMultiplayer;
    }

    private static void ResetRuntimeState()
    {
        _armed = false;
        _used = false;
        _upgradeRequested = false;
        _upgradeApplied = false;
        _reward = null;
        _rewardPlayer = null;
        _selectedCanonicalCard = null;
    }
}

internal static class CardUpgradeHelper
{
    private static readonly MethodInfo? UpgradeInternalMethod =
        AccessTools.Method(
            typeof(CardModel),
            "UpgradeInternal"
        );

    public static bool TryUpgrade(CardModel card)
    {
        if (card.IsUpgraded)
        {
            return true;
        }

        if (!card.IsUpgradable)
        {
            return false;
        }

        if (UpgradeInternalMethod == null)
        {
            OverlayBootstrap.Trace(
                "Upgrade failed: CardModel.UpgradeInternal not found"
            );

            return false;
        }

        try
        {
            UpgradeInternalMethod.Invoke(card, null);

            bool upgraded = card.IsUpgraded;

            OverlayBootstrap.Trace(
                "Upgrade result: " +
                card.Id.Entry +
                ", upgraded=" +
                upgraded
            );

            return upgraded;
        }
        catch (Exception e)
        {
            OverlayBootstrap.Trace(
                "Upgrade failed for " +
                card.Id.Entry +
                ": " +
                e
            );

            return false;
        }
    }
}