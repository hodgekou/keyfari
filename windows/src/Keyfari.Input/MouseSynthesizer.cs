// SPDX-License-Identifier: GPL-3.0-only
// Derived from Utils.swift in Vimac (https://github.com/nchudleigh/vimac),
// Copyright © 2019 Dexter Leng, licensed under GPL-3.0.

using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using Point = Keyfari.Core.Point;

namespace Keyfari.Input;

/// <remarks>
/// Points are physical pixels on the virtual screen, which spans every display. <c>SendInput</c> takes
/// absolute positions normalised to 0–65535 across it. A double click needs no flag: Windows makes one
/// of two clicks that land within <c>GetDoubleClickTime</c> and the double-click rectangle.
/// </remarks>
public static partial class MouseSynthesizer
{
    private const MOUSE_EVENT_FLAGS Absolute =
        MOUSE_EVENT_FLAGS.MOUSEEVENTF_MOVE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_ABSOLUTE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_VIRTUALDESK;
    private const int DragSteps = 12;

    public static partial void Perform(ClickAction action, Point point)
    {
        var position = Normalise(point);
        var inputs = new List<INPUT>(10);
        if (action != ClickAction.MoveOnly)
        {
            // Set explicitly, as on macOS: the user may still hold the modifier that selected this action,
            // and it must not turn a right click into a shift-right click.
            SyntheticEvent.AddReleaseOfHeldModifiers(inputs, keep: action == ClickAction.ControlLeft ? Modifiers.Control : Modifiers.None);
        }
        inputs.Add(SyntheticEvent.Mouse(Absolute, position.X, position.Y));
        switch (action)
        {
            case ClickAction.Left:
                AddClick(inputs, position, right: false);
                break;
            case ClickAction.Right:
                AddClick(inputs, position, right: true);
                break;
            case ClickAction.Double:
                AddClick(inputs, position, right: false);
                AddClick(inputs, position, right: false);
                break;
            case ClickAction.ControlLeft:
                inputs.Add(SyntheticEvent.Key(ModifierKeys.LeftControl, isDown: true));
                AddClick(inputs, position, right: false);
                inputs.Add(SyntheticEvent.Key(ModifierKeys.LeftControl, isDown: false));
                break;
            case ClickAction.MoveOnly:
                break;
        }
        // One call, so the user's own input cannot land between the events.
        SyntheticEvent.Send(inputs);
    }

    public static partial void SecondClick(Point point)
    {
        var position = Normalise(point);
        var inputs = new List<INPUT>(6);
        SyntheticEvent.AddReleaseOfHeldModifiers(inputs, keep: Modifiers.None);
        AddClick(inputs, position, right: false);
        SyntheticEvent.Send(inputs);
    }

    /// <remarks>
    /// The pauses give the application under the pointer time to notice that a drag began and
    /// where it ended; without them most applications see a click, or drop too early. The steps also
    /// carry the pointer past <c>SM_CXDRAG</c>, the distance Windows needs before it calls it a drag.
    /// </remarks>
    public static async partial Task DragAsync(Point start, Point end)
    {
        var from = Normalise(start);
        var inputs = new List<INPUT>(6);
        SyntheticEvent.AddReleaseOfHeldModifiers(inputs, keep: Modifiers.None);
        inputs.Add(SyntheticEvent.Mouse(Absolute, from.X, from.Y));
        inputs.Add(SyntheticEvent.Mouse(Absolute | MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN, from.X, from.Y));
        SyntheticEvent.Send(inputs);
        await Task.Delay(120).ConfigureAwait(false);

        for (var step = 1; step <= DragSteps; step++)
        {
            var progress = (double)step / DragSteps;
            var position = Normalise(new Point(start.X + (end.X - start.X) * progress, start.Y + (end.Y - start.Y) * progress));
            SyntheticEvent.Send([SyntheticEvent.Mouse(Absolute, position.X, position.Y)]);
            await Task.Delay(20).ConfigureAwait(false);
        }

        await Task.Delay(120).ConfigureAwait(false);
        var to = Normalise(end);
        SyntheticEvent.Send([SyntheticEvent.Mouse(Absolute | MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP, to.X, to.Y)]);
    }

    public static partial void Move(Point point)
    {
        var position = Normalise(point);
        SyntheticEvent.Send([SyntheticEvent.Mouse(Absolute, position.X, position.Y)]);
    }

    public static partial Point? PointerPosition() =>
        // Fails while another desktop, such as the secure desktop, receives input.
        PInvoke.GetCursorPos(out var position) ? new Point(position.X, position.Y) : null;

    /// <summary>The button events carry the position too, so a pointer the user nudges meanwhile cannot move the click.</summary>
    private static void AddClick(List<INPUT> inputs, (int X, int Y) position, bool right)
    {
        var (down, up) = right
            ? (MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN, MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP)
            : (MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN, MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP);
        inputs.Add(SyntheticEvent.Mouse(Absolute | down, position.X, position.Y));
        inputs.Add(SyntheticEvent.Mouse(Absolute | up, position.X, position.Y));
    }

    private static (int X, int Y) Normalise(Point point)
    {
        var left = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        var top = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        var width = Math.Max(1, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN));
        var height = Math.Max(1, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN));
        return (Normalise(point.X, left, width), Normalise(point.Y, top, height));
    }

    /// <summary>
    /// Aims at the middle of the pixel's share of the 0–65535 range, so the pointer lands on that pixel
    /// whether Windows scales back by <c>size / 65536</c> or by <c>(size - 1) / 65535</c>, and rounds down or to nearest.
    /// </summary>
    private static int Normalise(double coordinate, int origin, int size)
    {
        // NaN or infinity would come from a broken element frame; park the pointer at the edge instead.
        var pixel = double.IsFinite(coordinate) ? Math.Round(coordinate) - origin : 0;
        var offset = (long)Math.Clamp(pixel, 0, size - 1);
        return (int)Math.Clamp((2 * offset + 1) * 65536 / (2L * size), 0, 65535);
    }
}
