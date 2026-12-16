// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

namespace GrasscutterTools.Modern
{
    internal partial class ArtifactStudio
    {
        private bool matching;
        private ArtifactRolls.Match suggestion;

        private void SetupTargets()
        {
            ToggleTarget.Click += (_, _) =>
            {
                matching = !matching;
                TargetValue.Clear();
                Render(false);
                if (matching)
                {
                    TargetValue.Focus();
                    Dispatcher.InvokeAsync(() => { if (matching) TargetPanel.BringIntoView(); }, DispatcherPriority.Loaded);
                }
            };
            TargetValue.TextChanged += (_, _) => { if (matching) PreviewTarget(); };
            TargetValue.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                matching = false;
                Render(false);
                ToggleTarget.Focus();
            };
            ApplyTarget.Click += (_, _) =>
            {
                if (!matching || suggestion == null || editing >= 0 || build.MainId == 0) return;
                var rolls = build.Rolls;
                int at = rolls.FindIndex(r => Stat(r.Id) == selectedStat);
                rolls.RemoveAll(r => Stat(r.Id) == selectedStat);
                rolls.InsertRange(at < 0 ? rolls.Count : at, suggestion.Rolls);
                string result = TargetResult.Text;
                ResetEdit();
                Render(true);
                NextStep.Text = "✓  " + selectedStat + "  ·  " + result;
                ToggleTarget.Focus();
            };
        }

        private void RenderTarget()
        {
            if (editing >= 0 || build.MainId == 0) matching = false;
            bool regular = stats[selectedStat].Any(id => id / 100000 == build.Stars && ArtifactRolls.Value(id).HasValue);
            if (!regular) matching = false;
            ToggleTarget.Visibility = regular && editing < 0 ? Visibility.Visible : Visibility.Collapsed;
            ToggleTarget.Content = matching
                ? UiText.Artifacts.ManualRolls
                : UiText.Artifacts.MatchATotal;
            TargetPanel.Visibility = matching ? Visibility.Visible : Visibility.Collapsed;
            ManualValues.Visibility = ManualActions.Visibility = RollPreview.Visibility =
                matching ? Visibility.Collapsed : Visibility.Visible;
            if (matching) PreviewTarget();
        }

        private void PreviewTarget()
        {
            var ids = stats[selectedStat];
            int sample = ids.First(id => id / 100000 == build.Stars && ArtifactRolls.Value(id).HasValue);
            bool percent = ArtifactRolls.Percent(sample);
            string Format(decimal n) => ArtifactRolls.Format(n, percent);
            TargetLabel.Text = UiText.Artifacts.TargetTotal + (percent ? "  %" : "");
            AutomationProperties.SetName(TargetValue, selectedStat + " " + TargetLabel.Text);

            int maxLevel = ArtifactBuild.MaxLevel(build.Stars);
            int limit = 1 + Math.Min(maxLevel, Math.Max(0, build.Level - page.MinLevel)) / 4;
            var existing = build.Rolls.Where(r => Stat(r.Id) == selectedStat).ToArray();
            int replace = existing.Length;
            ApplyTarget.Content = replace > 0
                ? UiText.Artifacts.ReplaceMatchingRows(replace)
                : UiText.Artifacts.AddTheseRolls;
            suggestion = null;
            if (CustomRolls && CheckCustomRolls(true, 1, out limit) is string issue)
            {
                TargetScope.Text = issue;
                TargetResult.Text = TargetDetails.Text = "";
                ApplyTarget.IsEnabled = false;
                return;
            }
            TargetScope.Text = $"{build.Stars}★  ·  " + UiText.Artifacts.UpToRollsForThisStatOther(limit);
            if (ArtifactRolls.TryTarget(TargetValue.Text, percent, out decimal target))
                suggestion = ArtifactRolls.Nearest(ids, build.Stars, limit, target);
            ApplyTarget.IsEnabled = suggestion != null;
            if (suggestion == null)
            {
                TargetResult.Text = "";
                TargetDetails.Text = UiText.Artifacts.EnterTheFinalSubstatValueEG +
                    Format(Math.Round(ArtifactRolls.Value(sample).Value * Math.Min(2, limit), percent ? 1 : 0, MidpointRounding.AwayFromZero));
                return;
            }
            decimal rounded = Math.Round(suggestion.Sum, percent ? 1 : 0, MidpointRounding.AwayFromZero);
            string kind = suggestion.Sum == target
                ? UiText.Artifacts.ExactSum
                : rounded == target
                    ? UiText.Artifacts.RoundedMatch
                    : UiText.Artifacts.Closest;
            TargetResult.Text = kind + "  " + Format(suggestion.Sum) +
                (rounded == suggestion.Sum ? "" : "   ≈ " + Format(rounded));
            TargetDetails.Text = string.Join(" + ", suggestion.Rolls.Select(r =>
                Format(ArtifactRolls.Value(r.Id).Value) + (r.Count > 1 ? " × " + r.Count : "")));
            if (replace > 0 && existing.All(r => ArtifactRolls.Value(r.Id).HasValue))
            {
                decimal previous = existing.Sum(r => ArtifactRolls.Value(r.Id).Value * r.Count);
                TargetDetails.Text = Format(previous) + " → " + TargetDetails.Text;
            }
        }
    }
}
