using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace PopMiMi;

internal sealed record Selection(string Text, bool Editable, Rect? Anchor);
internal sealed record SelectionProbe(Selection? Selection, bool MayUseClipboard, bool Editable);

internal static class SelectionReader
{
    internal static SelectionProbe Read(nint foreground, Native.Point pointer)
    {
        var focusWindow = Native.FocusedWindow(foreground);
        if (Native.IsNativePassword(focusWindow))
            return new(null, false, false);

        try
        {
            var focus = AutomationElement.FocusedElement;
            var hit = AutomationElement.FromPoint(new Point(pointer.X, pointer.Y));
            var focusPath = PathToWindow(focus, foreground);
            var hitPath = PathToWindow(hit, foreground);
            if (focusPath.Exists(IsPassword) || hitPath.Exists(IsPassword))
                return new(null, false, false);

            bool editableFocus = focusPath.Exists(IsEditableControl);
            var visited = new HashSet<AutomationElement>();
            bool foundTextProvider = false;
            // Prefer the control under the mouse. A focused editor can still have an unrelated selection.
            foreach (var path in new[] { hitPath, focusPath })
            {
                foreach (var element in path)
                {
                    if (!visited.Add(element) ||
                        !element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                        continue;

                    var textPattern = (TextPattern)pattern;
                    if (textPattern.SupportedTextSelection == SupportedTextSelection.None)
                        continue;

                    foundTextProvider = true;
                    var selection = ReadRanges(textPattern, pointer, editableFocus);
                    if (selection is not null)
                        return new(selection, false, selection.Editable);
                }
            }

            return new(null, !foundTextProvider && (hitPath.Count > 0 || focusPath.Count > 0), editableFocus);
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or
            COMException or UnauthorizedAccessException or ArgumentException)
        {
            // UI Automation providers can disappear or reject access during a gesture.
            return new(null, false, false);
        }
    }

    private static List<AutomationElement> PathToWindow(AutomationElement? element, nint foreground)
    {
        var path = new List<AutomationElement>();
        uint sourceProcess = Native.ProcessOf(foreground);
        bool belongs = false;
        for (int depth = 0; depth < 20 && element is not null; depth++)
        {
            var data = element.Current;
            if ((uint)data.ProcessId == (uint)Environment.ProcessId || data.ProcessId == 0)
                break;

            nint native = data.NativeWindowHandle;
            if (native != 0 && (native == foreground || Native.GetAncestor(native, 2) == foreground))
                belongs = true;
            else if (!belongs && (uint)data.ProcessId == sourceProcess && native == 0)
                belongs = true;
            else if (native != 0 && Native.GetAncestor(native, 2) != foreground)
                break;

            path.Add(element);
            if (native == foreground)
                break;
            element = TreeWalker.RawViewWalker.GetParent(element);
        }

        if (!belongs)
            path.Clear();
        return path;
    }

    private static bool IsPassword(AutomationElement element) =>
        Equals(element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, ignoreDefaultValue: true), true);

    private static bool IsEditableControl(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
            return !((ValuePattern)pattern).Current.IsReadOnly;

        return element.Current.ControlType == ControlType.Edit && element.Current.IsKeyboardFocusable;
    }

    private static Selection? ReadRanges(TextPattern provider, Native.Point pointer, bool editableFocus)
    {
        var parts = new List<string>();
        bool editable = false;
        bool hasEditInformation = false;
        double distance = double.MaxValue;
        Rect? anchor = null;

        foreach (var range in provider.GetSelection() ?? [])
        {
            if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0)
                continue;

            string text = range.GetText(-1);
            if (string.IsNullOrWhiteSpace(text))
                continue;
            parts.Add(text);

            if (range.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is bool readOnly)
            {
                hasEditInformation = true;
                editable |= !readOnly;
            }

            foreach (var rectangle in range.GetBoundingRectangles())
            {
                if (rectangle.IsEmpty || !double.IsFinite(rectangle.Top) || !double.IsFinite(rectangle.Bottom))
                    continue;
                double x = pointer.X - Math.Clamp(pointer.X, rectangle.Left, rectangle.Right);
                double y = pointer.Y - Math.Clamp(pointer.Y, rectangle.Top, rectangle.Bottom);
                double candidateDistance = x * x + y * y;
                if (candidateDistance < distance)
                {
                    distance = candidateDistance;
                    anchor = rectangle;
                }
            }
        }

        if (parts.Count == 0)
            return null;

        if (anchor is not null && distance > 240 * 240)
            return null;

        return new(string.Join(Environment.NewLine, parts), hasEditInformation ? editable : editableFocus, anchor);
    }
}
