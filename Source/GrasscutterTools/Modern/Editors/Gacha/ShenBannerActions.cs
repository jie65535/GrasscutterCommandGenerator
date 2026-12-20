// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace GrasscutterTools.Modern
{
    internal sealed class CalendarUnconfirmedException : Exception
    {
        internal CalendarUnconfirmedException(Exception inner) : base(UiText.Wishes.CheckBeforeRetry, inner) { }
    }

    internal partial class ShenBanners
    {
        private bool StillConnected()
        {
            if (IsCurrent) return true;
            Status.Text = UiText.Wishes.SessionChanged;
            return false;
        }

        private bool Confirm(string caption, string summary) =>
            WorkbenchDialog.Ask(Window.GetWindow(this), Server.Text + "\n" + UiText.Wishes.WholeRegion + "\n\n" + summary,
                caption, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

        private ShenSchedule Draft(bool remove)
        {
            var banner = selected.Banner;
            string raw = Schedule.Text.Trim();
            uint id;
            if (!remove && raw.Length == 0) id = book.NewId(pack);
            else if (!uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                     id == 0 || pack.Permanent.Contains(id)) throw new ArgumentException(UiText.Wishes.BadSchedule);

            var previous = book.Items.FirstOrDefault(r => r.Id == id);
            if (remove)
            {
                // A calendar key has no banner ID. Never take the currently selected template as the removal target.
                return new ShenSchedule
                {
                    Id = id, Banner = previous?.Banner ?? 0, Label = previous?.Label ?? "#" + id,
                    Five = previous?.Five ?? Array.Empty<int>(), Four = previous?.Four ?? Array.Empty<int>(),
                    Start = previous?.Start ?? 0, End = previous?.End ?? 0, Removed = true
                };
            }
            var five = Selected(5);
            var four = Selected(4);
            if (!banner.Accepts(five, four)) throw new ArgumentException(UiText.Wishes.BadUp);
            var entry = new ShenSchedule
            {
                Id = id, Banner = banner.Id, Start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                End = ShenSchedule.ParseEnd(End.Text),
                Label = $"#{banner.Id}   " + (five.Length == 0 ? selected.Name : Names(Prizes(five, Array.Empty<int>()))),
                Five = five.SequenceEqual(banner.Five) ? Array.Empty<int>() : five,
                Four = four.SequenceEqual(banner.Four) ? Array.Empty<int>() : four
            };
            entry.Validate(false);
            return entry;
        }

        private async Task Submit(bool remove)
        {
            if (busy || selected == null || !StillConnected()) return;
            try
            {
                var entry = Draft(remove);
                string summary = UiText.Wishes.ScheduleId + "   #" + entry.Id;
                if (remove) summary += "\n" + UiText.Wishes.RemoveById;
                else
                {
                    summary += "\n" + selected.Caption + "\n" + Names(Prizes(Selected(5), Selected(4))) +
                        "\n" + UiText.Wishes.LocalEnd + "   " + ShenSchedule.EndText(entry.End);
                    if (Schedule.Text.Trim().Length != 0) summary += "\n\n" + UiText.Wishes.ReplaceSchedule;
                    if (entry.Five.Length + entry.Four.Length > 0) summary += "\n" + UiText.Wishes.SameArt;
                }
                if (Confirm((string)(remove ? Stop : Publish).Content, summary))
                    await Send(entry);
            }
            catch (InvalidOperationException ex) when (ex.Message.StartsWith(UiText.Shen.PermissionDenied, StringComparison.Ordinal))
            {
                Status.Text = UiText.Shen.PermissionDenied + "  ·  admin.activity.calendar";
            }
            catch (Exception ex) { Status.Text = ex.Message; }
        }

        private async Task Send(ShenSchedule entry)
        {
            if (busy || !StillConnected()) return;
            Busy(true);
            try
            {
                try { await session.ChangeBannerAsync(entry, entry.Removed); }
                catch (CalendarUnconfirmedException) { entry.Unconfirmed = true; }
                string outcome = "#" + entry.Id + "   ·   " + (entry.Unconfirmed ? UiText.Wishes.CheckBeforeRetry :
                    entry.Removed ? UiText.Wishes.Closed : UiText.Wishes.Accepted);
                try { book.Save(entry); }
                catch (Exception)
                {
                    Status.Text = outcome + "\n" + UiText.Wishes.SaveError;
                    return;
                }
                if (disposed) return;
                RefreshHistory();
                if (!entry.Removed && !entry.Unconfirmed) Recall(entry);
                else
                {
                    Schedule.Text = entry.Unconfirmed ? entry.Id.ToString(CultureInfo.InvariantCulture) : "";
                    Advanced.IsExpanded = entry.Unconfirmed;
                }
                Status.Text = outcome;
            }
            finally { Busy(false); }
        }

        private async Task ReloadTables()
        {
            if (busy || !StillConnected() || !Confirm(UiText.Wishes.ReloadTables, UiText.Wishes.ReloadNote) ||
                !StillConnected()) return;
            Busy(true);
            string reply;
            try { reply = await session.ExecuteAsync("gacha reload"); }
            catch (Exception ex)
            {
                Status.Text = ex.Message + " " + UiText.Wishes.CheckBeforeRetry;
                return;
            }
            finally { Busy(false); }
            if (disposed) return;
            if (pack != null) await LoadPack(pack.Folder);
            else Status.Text = "";
            Status.Text = (reply + "\n" + Status.Text).Trim();
        }
    }
}
