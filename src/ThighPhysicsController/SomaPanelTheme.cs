using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ThighPhysicsController;

internal static class SomaPanelText
{
    private static readonly Dictionary<string, GUIContent> Labels = new Dictionary<string, GUIContent>();

    private sealed class NumericLabel
    {
        internal float Minimum, Maximum;
        internal GUIContent Content;
    }

    private static readonly Dictionary<string, List<NumericLabel>> NumericLabels =
        new Dictionary<string, List<NumericLabel>>();

    internal static void ClearCache()
    {
        Labels.Clear();
        NumericLabels.Clear();
    }

    internal static GUIContent Numeric(string label, string helpKey, float min, float max)
    {
        string key = helpKey ?? label;
        label = SomaLanguage.Tr(label);
        if (!NumericLabels.TryGetValue(key, out var ranges))
            NumericLabels.Add(key, ranges = new List<NumericLabel>());
        foreach (var range in ranges)
            if (range.Minimum == min && range.Maximum == max && range.Content.text == label)
                return range.Content;
        string limits = string.Format(CultureInfo.InvariantCulture, SomaLanguage.Tr("范围 {0} 至 {1}。"),
            min.ToString("0.########", CultureInfo.InvariantCulture),
            max.ToString("0.########", CultureInfo.InvariantCulture));
        var content = new GUIContent(label, Label(key).tooltip + " " + limits);
        ranges.Add(new NumericLabel { Minimum = min, Maximum = max, Content = content });
        return content;
    }

    internal static GUIContent Label(string text)
    {
        if (!Labels.TryGetValue(text, out GUIContent content))
        {
            content = new GUIContent(SomaLanguage.Tr(text), SomaLanguage.Tip(text));
            Labels.Add(text, content);
        }
        return content;
    }
}
