using Godot;

namespace S1Viewer;

/// <summary>
/// All input goes through abstract actions (D-004). Bindings are registered in code so they are
/// reviewable in one place; the real client will move them into project settings with rebinding.
/// </summary>
public static class InputSetup
{
    public static void Register()
    {
        Add("move_forward", Key.W, axis: (JoyAxis.LeftY, -1));
        Add("move_back", Key.S, axis: (JoyAxis.LeftY, 1));
        Add("move_left", Key.A, axis: (JoyAxis.LeftX, -1));
        Add("move_right", Key.D, axis: (JoyAxis.LeftX, 1));
        Add("look_up", null, axis: (JoyAxis.RightY, -1));
        Add("look_down", null, axis: (JoyAxis.RightY, 1));
        Add("look_left", null, axis: (JoyAxis.RightX, -1));
        Add("look_right", null, axis: (JoyAxis.RightX, 1));
        Add("fly_up", Key.Space, JoyButton.RightStick);
        Add("fly_down", Key.Shift, JoyButton.LeftStick);
        Add("zoom_in", null, axis: (JoyAxis.TriggerRight, 1), mouse: MouseButton.WheelUp);
        Add("zoom_out", null, axis: (JoyAxis.TriggerLeft, 1), mouse: MouseButton.WheelDown);
        Add("rotate_left", Key.Q, JoyButton.LeftShoulder);
        Add("rotate_right", Key.E, JoyButton.RightShoulder);
        Add("place_block", null, JoyButton.A, mouse: MouseButton.Left);
        Add("remove_block", null, JoyButton.B, mouse: MouseButton.Right);
        Add("toggle_camera", Key.Tab, JoyButton.Y);
        Add("cut_toggle", Key.C, JoyButton.DpadLeft);
        Add("cut_up", Key.Pageup, JoyButton.DpadUp);
        Add("cut_down", Key.Pagedown, JoyButton.DpadDown);
        Add("measure", Key.M, JoyButton.Start);
        Add("toggle_foveation", Key.F, JoyButton.X);
        Add("release_mouse", Key.Escape, JoyButton.Back);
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
