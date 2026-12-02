using Godot;

namespace UnwrittenRealms.Client;

/// <summary>
/// All input goes through abstract actions (D-004), registered in code so they are reviewable in one place.
/// Gamepad and mouse/keyboard are equal citizens; OpenXR bindings follow with the VR diorama.
/// </summary>
public static class InputSetup
{
    public static void Register()
    {
        Add("move_forward", Key.W, axis: (JoyAxis.LeftY, -1));
        Add("move_back", Key.S, axis: (JoyAxis.LeftY, 1));
        Add("move_left", Key.A, axis: (JoyAxis.LeftX, -1));
        Add("move_right", Key.D, axis: (JoyAxis.LeftX, 1));
        Add("look_left", null, axis: (JoyAxis.RightX, -1));
        Add("look_right", null, axis: (JoyAxis.RightX, 1));
        Add("look_up", null, axis: (JoyAxis.RightY, -1));
        Add("look_down", null, axis: (JoyAxis.RightY, 1));
        Add("toggle_camera", Key.F5, JoyButton.Back);
        InputMap.ActionAddEvent("toggle_camera", new InputEventKey { PhysicalKeycode = Key.F3 });
        Add("game_menu", Key.Escape);
        Add("inventory", Key.E);
        Add("build_menu", Key.F7);
        Add("sprint", Key.Ctrl);
        Add("pick_block", null, mouse: MouseButton.Middle);
        for (var slot = 1; slot <= 9; slot++) Add($"hotbar_{slot}", (Key)((long)Key.Key1 + slot - 1));
        Add("zoom_in", null, axis: (JoyAxis.TriggerRight, 1));
        Add("zoom_out", null, axis: (JoyAxis.TriggerLeft, 1));
        Add("zoom_step_in", null, mouse: MouseButton.WheelUp);
        Add("zoom_step_out", null, mouse: MouseButton.WheelDown);
        Add("rotate_left", Key.Left, JoyButton.LeftShoulder);
        Add("rotate_right", Key.Right, JoyButton.RightShoulder);
        Add("jump", Key.Space);
        Add("kneel", Key.Shift);
        Add("slide", Key.Z);
        Add("place_block", null, JoyButton.A, mouse: MouseButton.Right);
        Add("remove_block", null, JoyButton.B, mouse: MouseButton.Left);
        Add("mine_below", Key.V, JoyButton.RightStick);
        Add("terrain_mode", Key.F2, JoyButton.LeftStick);
        Add("next_block", Key.R, JoyButton.DpadRight);
        Add("talk", Key.T, JoyButton.X);
        Add("interact", Key.G, JoyButton.Y);
        Add("herd_animal", Key.H);
        Add("hunt_animal", Key.J);
        Add("craft_planks", Key.K);
        Add("craft_thatch", Key.L);
        Add("craft_half_timber", Key.B);
        Add("craft_rail_x", Key.O);
        Add("craft_rail_z", Key.P);
        Add("craft_bandage", Key.U);
        Add("use_bandage", Key.I);
        Add("craft_vest", Key.N);
        Add("toggle_vest", Key.M);
        Add("cut_toggle", Key.C, JoyButton.DpadLeft);
        Add("cut_up", Key.Pageup, JoyButton.DpadUp);
        Add("cut_down", Key.Pagedown, JoyButton.DpadDown);
        Add("toggle_foveation", Key.F);
        Add("deliver_bridge_day", Key.F6);
        Add("retry_connection", Key.F8);
        Add("toggle_progress", Key.F4);
        Add("toggle_help", Key.F1, JoyButton.Start);
    }

    private static void Add(string action, Key? key, JoyButton? button = null,
        (JoyAxis axis, float value)? axis = null, MouseButton? mouse = null)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, deadzone: 0.2f);
        if (key is { } k) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
        if (button is { } b) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = b });
        if (axis is { } a) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = a.axis, AxisValue = a.value });
        if (mouse is { } m) InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = m });
    }
}
