using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;

namespace CardPickerMod.CardPickerModCode;

[HarmonyPatch(typeof(NGame), "LoadMainMenu")]
internal static class MainMenuOverlayPatch
{
    [HarmonyPostfix]
    private static void Postfix(NGame __instance)
    {
        OverlayBootstrap.Schedule(__instance.GetTree());
    }
}

internal static class OverlayBootstrap
{
    private static CardPickerOverlay? _overlay;
    private static SceneTree? _tree;

    private static bool _waiting;
    private static int _frames;

    private static bool _inputAttached;
    private static bool _gWasDown;

    private static readonly string ProbePath =
        System.IO.Path.Combine(
            System.Environment.GetFolderPath(
                System.Environment.SpecialFolder.DesktopDirectory
            ),
            "CardPickerMod_initialize.txt"
        );

    internal static void Trace(string message)
    {
        try
        {
            System.IO.File.AppendAllText(
                ProbePath,
                $"[Overlay] {message}{System.Environment.NewLine}"
            );
        }
        catch
        {
        }
    }

    public static void ScheduleFromCurrentTree()
    {
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            Schedule(tree);
        }
        else
        {
            Trace("Initialize 时 SceneTree 尚未存在");
        }
    }

    public static void Schedule(SceneTree tree)
    {
        _tree = tree;

        AttachInputListener(tree);

        if (
            _overlay != null &&
            GodotObject.IsInstanceValid(_overlay)
        )
        {
            Trace("Overlay 已存在");
            return;
        }

        if (_waiting)
        {
            return;
        }

        _frames = 0;
        _waiting = true;

        tree.ProcessFrame += AttachWhenReady;

        Trace("开始等待场景树");
    }

    private static void AttachInputListener(SceneTree tree)
    {
        if (_inputAttached)
        {
            return;
        }

        _inputAttached = true;

        tree.ProcessFrame += CheckToggleKey;

        Trace("G 键监听已启用");
    }

    private static void CheckToggleKey()
    {
        if (
            _overlay != null &&
            GodotObject.IsInstanceValid(_overlay)
        )
        {
            _overlay.UpdateDrag();
        }

        bool gDown =
            Input.IsKeyPressed(Key.G) ||
            Input.IsPhysicalKeyPressed(Key.G);

        if (gDown && !_gWasDown)
        {
            if (
                _overlay != null &&
                GodotObject.IsInstanceValid(_overlay)
            )
            {
                _overlay.TogglePanel();
            }
            else
            {
                Trace("G pressed, but Overlay does not exist yet");
            }
        }

        _gWasDown = gDown;
    }

    private static void AttachWhenReady()
    {
        if (_tree == null)
        {
            _waiting = false;
            return;
        }

        _frames++;

        if (_frames < 2 || _tree.Root == null)
        {
            return;
        }

        _tree.ProcessFrame -= AttachWhenReady;
        _waiting = false;

        if (
            _overlay != null &&
            GodotObject.IsInstanceValid(_overlay)
        )
        {
            Trace("Overlay 已存在");
            return;
        }

        _overlay = new CardPickerOverlay();
        _overlay.Name = "CardPickerOverlay";
        _overlay.ProcessMode = Node.ProcessModeEnum.Always;

        _overlay.BuildNow();

        _tree.Root.AddChild(_overlay);

        _overlay.AfterAttached();

        Trace("Overlay 已加入 Root");
    }
}