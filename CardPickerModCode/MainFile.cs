using System.Reflection;
using Godot;
using Godot.Bridge;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace CardPickerMod.CardPickerModCode;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "CardPickerMod";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } =
        new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);

    public static void Initialize()
    {
        OverlayBootstrap.Trace("Initialize entered");

        try
        {
            ScriptManagerBridge.LookupScriptsInAssembly(
                Assembly.GetExecutingAssembly()
            );

            OverlayBootstrap.Trace("Scripts registered");

            new Harmony(ModId).PatchAll(
                Assembly.GetExecutingAssembly()
            );

            OverlayBootstrap.Trace("Harmony PatchAll completed");

            OverlayBootstrap.ScheduleFromCurrentTree();
        }
        catch (System.Exception e)
        {
            OverlayBootstrap.Trace("Initialize error: " + e);
        }
    }
}