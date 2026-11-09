using System;
using System.Collections.Generic;
using Godot;

namespace Convergence.UI;

public static class UiNavigation
{
    private static readonly (string Action, JoyButton Button, JoyAxis Axis, float AxisValue)[] Directions =
    {
        ("ui_up", JoyButton.DpadUp, JoyAxis.LeftY, -1.0f),
        ("ui_down", JoyButton.DpadDown, JoyAxis.LeftY, 1.0f),
        ("ui_left", JoyButton.DpadLeft, JoyAxis.LeftX, -1.0f),
        ("ui_right", JoyButton.DpadRight, JoyAxis.LeftX, 1.0f)
    };

    public static void Configure(Node root, IReadOnlyList<Button> orderedButtons, Button? initialFocus = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(orderedButtons);
        EnsureGamepadActions();

        var focusableButtons = new List<Button>();
        foreach (Button button in orderedButtons)
        {
            if (!GodotObject.IsInstanceValid(button) || !button.IsInsideTree() || button.Disabled)
                continue;

            button.FocusMode = Control.FocusModeEnum.All;
            focusableButtons.Add(button);
        }

        for (int index = 0; index < focusableButtons.Count; index++)
        {
            Button current = focusableButtons[index];
            Button previous = focusableButtons[(index - 1 + focusableButtons.Count) % focusableButtons.Count];
            Button next = focusableButtons[(index + 1) % focusableButtons.Count];
            if (focusableButtons.Count > 1)
            {
                current.FocusNeighborTop = current.GetPathTo(previous);
                current.FocusNeighborLeft = current.GetPathTo(previous);
                current.FocusNeighborBottom = current.GetPathTo(next);
                current.FocusNeighborRight = current.GetPathTo(next);
            }
        }

        Button? focusTarget = initialFocus is not null && focusableButtons.Contains(initialFocus)
            ? initialFocus
            : focusableButtons.Count > 0
                ? focusableButtons[0]
                : null;
        focusTarget?.CallDeferred(Control.MethodName.GrabFocus);
    }

    public static void ConfigureAllButtons(Node root, Button? initialFocus = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        var buttons = new List<Button>();
        CollectButtons(root, buttons);
        Configure(root, buttons, initialFocus);
    }

    public static void EnsureGamepadNavigationActions() => EnsureGamepadActions();

    private static void CollectButtons(Node node, List<Button> buttons)
    {
        if (node is Button button)
            buttons.Add(button);
        foreach (Node child in node.GetChildren())
            CollectButtons(child, buttons);
    }

    private static void EnsureGamepadActions()
    {
        AddGamepadButton("ui_accept", JoyButton.A);
        AddGamepadButton("ui_cancel", JoyButton.B);
        AddGamepadButton("ui_accept", JoyButton.Start);

        foreach ((string action, JoyButton button, JoyAxis axis, float axisValue) in Directions)
        {
            AddGamepadButton(action, button);
            AddGamepadAxis(action, axis, axisValue);
        }
    }

    private static void AddGamepadButton(string action, JoyButton button)
    {
        EnsureAction(action);
        foreach (InputEvent existing in InputMap.ActionGetEvents(action))
        {
            if (existing is InputEventJoypadButton joypadButton &&
                joypadButton.ButtonIndex == button)
                return;
        }

        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
    }

    private static void AddGamepadAxis(string action, JoyAxis axis, float axisValue)
    {
        EnsureAction(action);
        foreach (InputEvent existing in InputMap.ActionGetEvents(action))
        {
            if (existing is InputEventJoypadMotion motion &&
                motion.Axis == axis &&
                Mathf.IsEqualApprox(motion.AxisValue, axisValue))
                return;
        }

        InputMap.ActionAddEvent(action, new InputEventJoypadMotion
        {
            Axis = axis,
            AxisValue = axisValue
        });
    }

    private static void EnsureAction(string action)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);
    }
}
