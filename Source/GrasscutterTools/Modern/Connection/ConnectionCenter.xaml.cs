// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrasscutterTools.DispatchServer;
using GrasscutterTools.OpenCommand;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Microsoft.Win32;

namespace GrasscutterTools.Modern
{
    internal partial class ConnectionCenter : UserControl, IDisposable
    {
        private readonly PageOpenCommand page;
        private readonly ServerVault vault;
        private readonly Action refresh;
        private static readonly ServerFamily[] Families = { ServerFamily.Grasscutter, ServerFamily.LunaGC, ServerFamily.OpenShen, ServerFamily.AstaPS };
        private ServerFamily Family => Families[Math.Max(0, ServerType.SelectedIndex)];
        private bool Grpc => Family == ServerFamily.OpenShen;
        private bool console, loading, closed;
        private OpenCommandAPI pending;
        private ShenClient shen;
        private ServerProfile selected;
        private CancellationTokenSource request;
        private int draftRevision;
        private readonly Dictionary<string, DateTime> sent = new();
        private readonly DispatcherTimer resendTimer = new();
        private string testCaption;
        internal ServerProfile Active { get; private set; }
        internal bool InTool => Subpage.Visibility == Visibility.Visible;
        internal bool Connected => Active?.Family switch
        {
            ServerFamily.OpenShen => shen != null,
            _ => Common.OC?.CanInvoke == true
        };
        private static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        internal ConnectionCenter(PageOpenCommand page, Action refresh, Brush cover, ServerVault storage = null)
        {
            this.page = page;
            this.refresh = refresh;
            vault = storage ?? new ServerVault();
            InitializeComponent();
            Cover.Background = cover;
            Localize();
            ServerType.SelectionChanged += (_, _) =>
            {
                if (!loading) LoadProfile(new ServerProfile { Family = Family, Address = ServerProfile.DefaultAddress(Family) });
            };
            Address.TextChanged += (_, _) =>
            {
                if (loading) return;
                // Changing the destination always breaks the credential association.
                selected = null;
                KeyBox.Clear();
                ResetCode();
                ShowWarning();
            };
            void EditProfile(bool identityChanged)
            {
                if (loading) return;
                if (selected == null && pending == null)
                {
                    DraftChanged();
                    if (Feedback.Visibility == Visibility.Visible) Notice("");
                    RefreshResend();
                    return;
                }
                bool hadCredential = !string.IsNullOrEmpty(selected?.Secret);
                selected = null;
                if (identityChanged && hadCredential && Grpc) KeyBox.Clear();
                ResetCode();
            }
            PlayerId.TextChanged += (_, _) => EditProfile(true);
            KeyBox.PasswordChanged += (_, _) => EditProfile(false);
            Region.TextChanged += (_, _) => EditProfile(true);
            Pem.TextChanged += (_, _) => EditProfile(true);
            ByPlayer.Click += (_, _) => SetMode(false);
            ByKey.Click += (_, _) => SetMode(true);
            Browse.Click += (_, _) =>
            {
                var dialog = new OpenFileDialog { Filter = "PEM (*.pem;*.crt)|*.pem;*.crt|*.*|*.*" };
                if (dialog.ShowDialog() == true) Pem.Text = dialog.FileName;
            };
            Test.Click += async (_, _) => await Submit(pending == null, pending != null);
            // This button becomes Cancel while the request is in flight. A second
            // mouse-down in the same double-click should not undo the first click.
            Connect.PreviewMouseDown += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && e.ClickCount > 1) e.Handled = true;
            };
            Connect.PreviewKeyDown += (_, e) =>
            {
                if (e.IsRepeat && e.Key is Key.Enter or Key.Space) e.Handled = true;
            };
            Connect.Click += async (_, _) =>
            {
                if (request != null) request.Cancel();
                else await Submit(false);
            };
            Inputs.PreviewKeyDown += async (_, e) =>
            {
                if (e.Key != Key.Enter || e.OriginalSource is not (TextBox or PasswordBox)) return;
                e.Handled = true;
                if (e.IsRepeat || IsActiveDraft) return;
                if (e.OriginalSource == Address && !Grpc) await Submit(true);
                else await Submit(false);
            };
            Disconnect.Click += (_, _) => DisconnectActive();
            Resume.Click += (_, _) => OpenTools();
            Trouble.Content = SupportGuide.Caption;
            Trouble.Click += (_, _) => ShowSupport();
            Install.Click += (_, _) => OpenGuide();
            Install.AllowDrop = true;
            Install.PreviewDragOver += PluginGuide.DragFolder;
            Install.PreviewDrop += async (_, e) =>
            {
                if (request != null || PluginGuide.DroppedPath(e) is not string root) return;
                e.Handled = true;
                OpenGuide(false);
                if (Tool.Content is PluginGuide guide) await guide.ScanSelection(root);
            };
            Utilities.Click += (_, _) => OpenUtilities();
            Return.Click += (_, _) => CloseTool();
            var legacy = page.CurrentProfile();
            if (Common.OC?.CanInvoke == true) Active = legacy;
            // A fresh OpenCommand form starts with in-game verification. Preserve
            // the identity of active and saved sessions, including console logins.
            LoadProfile(Active ?? vault.Accounts.FirstOrDefault() ?? new ServerProfile
            {
                Family = legacy.Family, Address = legacy.Address, Uid = legacy.Uid, Console = false
            });
            RefreshSession();
            RefreshSaved();
            resendTimer.Tick += (_, _) => RefreshResend();
            Loaded += (_, _) => RefreshResend();
            Test.IsVisibleChanged += (_, _) => RefreshResend();
            Unloaded += (_, _) => { resendTimer.Stop(); request?.Cancel(); };
        }

        internal bool Connecting => request != null;

        // Language changes must not reconnect, save credentials or rerun any action.
        internal void TakeSession(ConnectionCenter previous)
        {
            Active = previous.Connected ? previous.Active : null;
            shen = previous.shen;
            previous.shen = null;
            // The draft can address a different server from the active session.
            // Restore its exact fields together so edit handlers cannot invalidate a pending code.
            loading = true;
            try
            {
                ServerType.SelectedIndex = previous.ServerType.SelectedIndex;
                Address.Text = previous.Address.Text;
                PlayerId.Text = previous.PlayerId.Text;
                Region.Text = previous.Region.Text;
                Pem.Text = previous.Pem.Text;
                KeyBox.Password = previous.KeyBox.Password;
                Code.Text = previous.Code.Text;
                selected = previous.selected;
                console = previous.console;
                pending = previous.pending;
                foreach (var entry in previous.sent) sent[entry.Key] = entry.Value;
            }
            finally { loading = false; }
            ConfigureForm();
            ShowWarning();
            RefreshSession();
        }

        private void LoadProfile(ServerProfile p)
        {
            loading = true;
            ServerType.SelectedIndex = Array.IndexOf(Families, p.Family);
            Address.Text = p.Address;
            PlayerId.Text = p.Uid == 0 ? "" : p.Uid.ToString();
            Region.Text = p.Region ?? "";
            Pem.Text = p.Certificate ?? "";
            KeyBox.Password = p.Console ? p.Secret ?? "" : "";
            console = Grpc || p.Console;
            selected = p;
            loading = false;
            ResetCode();
            FormScroll.ScrollToTop();
            ShowWarning();
        }

        private void SetMode(bool useKey)
        {
            if (useKey == console && (!SavedPlayer || IsActiveDraft)) return;
            console = useKey;
            selected = null;
            KeyBox.Clear();
            ResetCode();
        }

        private void DraftChanged()
        {
            draftRevision++;
            request?.Cancel();
        }

        private void ResetCode()
        {
            DraftChanged();
            pending = null;
            Code.Clear();
            Notice("");
            ConfigureForm();
        }

        private void ConfigureForm()
        {
            Configure();
            testCaption = (string)Test.Content;
            RefreshResend();
        }

        private TimeSpan ResendDelay()
        {
            if (console || SavedPlayer || sent.Count == 0 || !uint.TryParse(PlayerId.Text, out var uid))
                return TimeSpan.Zero;
            string host;
            try { host = pending?.Host ?? ServerProfile.Normalize(Address.Text, false); }
            catch (FormatException) { return TimeSpan.Zero; }
            return sent.TryGetValue(host + "/" + uid, out var until) ? until - DateTime.UtcNow : TimeSpan.Zero;
        }

        private void RefreshResend()
        {
            resendTimer.Stop();
            if (closed) return;
            // Use the same deadline as Submit, including after a hidden page is shown again.
            var left = request == null ? ResendDelay() : TimeSpan.Zero;
            bool waiting = left > TimeSpan.Zero;
            int seconds = (int)Math.Ceiling(left.TotalSeconds);
            bool waitingForResend = waiting && pending != null;
            Test.IsEnabled = request == null && !waitingForResend;
            Test.Content = waitingForResend ? UiText.Connection.ResendInS(seconds) : testCaption;
            Test.ToolTip = waitingForResend ? UiText.Connection.AlreadyHaveACodeVerifyItNow : null;
            Connect.ToolTip = waiting && pending == null ? UiText.Connection.TryAgainInS(seconds) : null;
            if (request == null && pending == null && !console && !SavedPlayer)
            {
                // An expired code or a changed draft leaves no verification to
                // complete, so the primary action now requests the next code.
                Connect.IsEnabled = !waiting;
                Connect.Content = waiting ? UiText.Connection.ResendInS(seconds) : UiText.Connection.SendCode;
            }
            if (!waiting || !IsLoaded || !Test.IsVisible) return;
            // Wake up when the displayed second changes, even if a request ended mid-second.
            resendTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, left.TotalMilliseconds - (seconds - 1) * 1000));
            resendTimer.Start();
        }

        private void ShowWarning()
        {
            try
            {
                var uri = new Uri(ServerProfile.Normalize(Address.Text, Grpc));
                Warning.Visibility = Show(uri.Scheme == "http" && !uri.IsLoopback);
            }
            catch (FormatException) { Warning.Visibility = Visibility.Collapsed; }
        }

        private void Notice(string text)
        {
            Feedback.ToolTip = Feedback.Text = text;
            Feedback.Visibility = Show(!string.IsNullOrEmpty(text));
        }

        private bool SavedPlayer => !console && !string.IsNullOrWhiteSpace(selected?.Secret);
        // Editing any connection field detaches selected from the live session.
        private bool MatchesSession => selected != null && Active?.SameAccount(selected) == true &&
            selected.Secret == Active.Secret && selected.Certificate == Active.Certificate;
        private bool IsActiveDraft => MatchesSession && Connected;

        private ServerProfile ReadInputs(bool probe)
        {
            var p = new ServerProfile
            {
                Family = Family, Console = console, Address = ServerProfile.Normalize(Address.Text, Grpc),
                LocalRoot = selected?.LocalRoot,
                Secret = console ? KeyBox.Password.Trim() : selected?.Secret,
                Region = Grpc ? Region.Text.Trim() : null,
                Certificate = Grpc ? Pem.Text.Trim() : null
            };
            if (!probe && (!console || Grpc))
            {
                if (!uint.TryParse(PlayerId.Text.Trim(), out uint value) || value == 0 || (!Grpc && value > int.MaxValue))
                {
                    PlayerId.Focus();
                    throw new InputError(UiText.Connection.EnterTheUIDShownInTheGame);
                }
                p.Uid = value;
            }
            if (console && (!probe || Grpc) && string.IsNullOrEmpty(p.Secret))
            {
                KeyBox.Focus();
                throw new InputError(UiText.Connection.EnterTheTokenProvidedByTheServer);
            }
            return p;
        }

        internal async Task Submit(bool probe, bool resend = false, bool startup = false)
        {
            if (closed || request != null || !probe && IsActiveDraft) return;
            ServerProfile profile;
            try { profile = ReadInputs(probe); }
            catch (Exception ex) { Notice(Explain(ex)); return; }
            if (startup && (string.IsNullOrEmpty(profile.Secret) || Common.OC?.CanInvoke == true)) return;
            if (!probe && (pending == null || resend) && ResendDelay() > TimeSpan.Zero)
            {
                RefreshResend();
                return;
            }
            int revision = draftRevision;
            bool verifying = false;
            using var operation = new CancellationTokenSource();
            request = operation;
            RefreshResend();
            var cancel = operation.Token;
            SessionBar.IsEnabled = Inputs.IsEnabled = RecentCard.IsEnabled = Install.IsEnabled = Trouble.IsEnabled = Utilities.IsEnabled = false;
            Connect.IsEnabled = true;
            Connect.Content = UiText.Common.Cancel;
            Notice(UiText.Connection.Connecting);
            ShenClient candidate = null;
            try
            {
                if (Grpc)
                {
                    candidate = new ShenClient(profile.Address, profile.Secret, profile.Region, profile.Certificate);
                    var result = await candidate.ProbeAsync(cancel);
                    cancel.ThrowIfCancellationRequested();
                    if (probe) { Notice(result); return; }
                    await candidate.DiscoverAsync(cancel);
                    cancel.ThrowIfCancellationRequested();
                    if (startup && Common.OC?.CanInvoke == true) return;
                    Activate(profile, null, candidate, startup: startup);
                    candidate = null;
                    return;
                }

                bool resume = SavedPlayer;
                var api = resend || pending == null ? new OpenCommandAPI(profile.Address) : pending;
                if (resend && pending != null) api.CopyDiscovery(pending);
                if (pending == null || probe)
                {
                    try { await api.Ping(cancel); }
                    catch (OpenCommandAPI.InvokeException ex) when (ex.Code is 400 or 401 or 403)
                    {
                        // Ping does not include a token or code. Do not blame or
                        // discard the credentials that have not yet been tried.
                        throw new InputError(UiText.Connection.NoOpenCommandResponseCheckThePluginAddress + $" ({ex.Code})");
                    }
                    catch (Exception ex) when (probe && !cancel.IsCancellationRequested)
                    {
                        await ShowServerStatus(profile.Address, Explain(ex), cancel);
                        return;
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (probe)
                    {
                        string details = (api.DetectedFamily is { } detected ? $"{detected} {api.GameVersion}  ·  " : "") +
                            "OpenCommand " + api.ReportedVersion + "  ·  " +
                        (!console && !SavedPlayer
                            ? UiText.Connection.ReadyChooseSendCodeToContinue
                            : UiText.Connection.PluginAvailable);
                        await ShowServerStatus(profile.Address, details, cancel);
                        return;
                    }
                }
                if (!console && !resume && (pending == null || resend))
                {
                    var key = profile.Address + "/" + profile.Uid;
                    try { await api.SendCode((int)profile.Uid, cancel); }
                    catch (OpenCommandAPI.InvokeException ex) when (ex.Code == 404)
                    {
                        throw new InputError(UiText.Connection.PlayerOfflineSignInToTheGame);
                    }
                    catch (OpenCommandAPI.InvokeException ex) when (ex.Code == 403)
                    {
                        throw new InputError(UiText.Connection.WaitBeforeRequestingAnotherCodeCheckThe);
                    }
                    cancel.ThrowIfCancellationRequested();
                    sent[key] = DateTime.UtcNow.AddMinutes(1);
                    Code.Clear();
                    pending = api;
                    Notice(UiText.Connection.CodeSentCheckYourInGameMessages);
                    return;
                }

                int code = 0;
                if (console || resume) api.Token = profile.Secret;
                else if (Code.Text.Length != 4 || !Code.Text.All(c => c >= '0' && c <= '9') || !int.TryParse(Code.Text, out code))
                    throw new InputError(UiText.Connection.EnterTheFourDigitCodeFromThe);
                // Older plugins only accept verify while a player code is pending.
                // Restore a saved player session after ping, and handle expiry on first use.
                if (resume) api.RestorePlayerSession();
                else
                {
                    verifying = true;
                    await api.Verify(code, cancel);
                }
                cancel.ThrowIfCancellationRequested();
                profile.Secret = api.Token;
                // A legacy endpoint may not advertise a dialect. Keep the selected
                // family in that case, including for saved accounts and code resends.
                if (api.DetectedFamily is { } detectedFamily)
                    profile.Family = detectedFamily;
                pending = null;
                Code.Clear();
                if (startup && Common.OC?.CanInvoke == true) return;
                Activate(profile, api, null, resume, startup);
            }
            catch (Exception ex)
            {
                if (closed || revision != draftRevision) return;
                if (verifying && !cancel.IsCancellationRequested && ex is OpenCommandAPI.InvokeException { Code: 401 or 403 })
                {
                    pending = null;
                    Code.Clear();
                    selected = null;
                }
                Notice(cancel.IsCancellationRequested ? UiText.Connection.Cancelled : Explain(ex));
            }
            finally
            {
                candidate?.Dispose();
                request = null;
                if (!closed)
                {
                    SessionBar.IsEnabled = Inputs.IsEnabled = RecentCard.IsEnabled = Install.IsEnabled = Trouble.IsEnabled = Utilities.IsEnabled = true;
                    ConfigureForm();
                    if (pending != null && IsVisible && !cancel.IsCancellationRequested)
                    {
                        Code.Focus();
                        Code.SelectAll();
                        Code.BringIntoView();
                    }
                }
            }
        }

        private async Task ShowServerStatus(string address, string details, CancellationToken cancel)
        {
            Notice(details);
            try
            {
                var status = await DispatchServerAPI.QueryServerStatus(address, cancel);
                if (!cancel.IsCancellationRequested && status != null)
                    Notice(details + Environment.NewLine + status.Version + "  ·  " +
                        UiText.Connection.Online + status.PlayerCount +
                        (status.MaxPlayer > 0 ? "/" + status.MaxPlayer : ""));
            }
            catch (Exception) { cancel.ThrowIfCancellationRequested(); } // Optional endpoint.
        }

        internal void CheckExpiry()
        {
            if (Active == null || Connected || request != null) return;
            bool editingExpired = MatchesSession;
            Active = null;
            SessionBar.Visibility = Visibility.Collapsed;
            SessionText.ToolTip = SessionText.Text = "";
            if (!editingExpired) return;
            selected = null;
            ResetCode();
            Notice(UiText.Connection.SessionExpiredSignInAgain);
        }

        private bool SaveProfile(ServerProfile profile)
        {
            try { vault.Store(profile); }
            catch { return false; }
            RefreshSaved();
            return true;
        }

        private void Activate(ServerProfile profile, OpenCommandAPI api, ShenClient next, bool restored = false, bool startup = false)
        {
            // Switch only after the handshake. The command dock only receives OpenCommand sessions.
            shen?.Dispose();
            shen = next;
            if (profile.Family != Family)
            {
                loading = true;
                try { ServerType.SelectedIndex = Array.IndexOf(Families, profile.Family); }
                finally { loading = false; }
            }
            Active = selected = profile;
            if (!startup && !string.IsNullOrEmpty(profile.LocalRoot) && Core.Storage.ServerDirectory.Current is { Manual: false, Root: null })
                Properties.Settings.Default.ServerFolder = profile.LocalRoot;
            page.UseModernProfile(profile, api);
            bool stored = startup || SaveProfile(profile);
            RefreshSession();
            Motion.Enter(SessionBar, -5);
            Notice(!stored ? StorageError : restored
                ? UiText.Connection.SessionRestoredTheNextActionChecksExpiry
                : "");
            if (next != null && !startup) OpenTools();
        }

        private void DisconnectActive()
        {
            if (request != null || Active == null) return;
            if (InTool) CloseTool();
            // The form can already hold a different server, including a pending verification.
            // End only the live session. Never refill the form from Active on disconnect.
            if (IsActiveDraft) Notice("");
            shen?.Dispose();
            shen = null;
            Active = null;
            page.UseModernProfile(null, null);
            ConfigureForm();
            RefreshSession();
        }

        internal void RefreshSession()
        {
            SessionBar.Visibility = Show(Active != null && Connected);
            Resume.Visibility = Show(Active?.Family == ServerFamily.OpenShen && Connected);
            SessionText.ToolTip = SessionText.Text = Active == null ? "" : ConnectedLabel + "  ·  " + AccountLabel(Active);
            refresh();
        }

        private void OpenTools()
        {
            if (Active?.Family == ServerFamily.OpenShen && Connected)
                OpenTool(new ShenStudio(shen, Active.Uid), Active.ToString());
        }

        internal void ShowSupport()
        {
            if (request != null) return;
            if (InTool) CloseTool();
            var guide = new SupportGuide(Grpc, CloseTool, () => OpenGuide());
            OpenTool(guide, SupportGuide.Caption);
            guide.Query.Focus();
        }

        internal void OpenGuide(bool suggest = true, PluginGuide.Inspection shortcut = null, bool ready = false)
        {
            PluginGuide local = null;
            local = new PluginGuide(Family.ToString(), CloseTool, host =>
            {
                CloseTool();
                if (local.IsOpenShen != Grpc)
                    LoadProfile(new ServerProfile { Family = local.IsOpenShen ? ServerFamily.OpenShen : ServerFamily.Grasscutter, Address = host });
                else Address.Text = host;
                Address.Focus();
            }, async profile =>
            {
                if (closed || request != null || !InTool) return;
                CloseTool();
                LoadProfile(profile);
                await Submit(false);
            });
            OpenTool(local, UiText.Help.LocalServer);
            if (!suggest) return;
            var location = Core.Storage.ServerDirectory.Current;
            if (location.Root != null)
            {
                if (shortcut != null && Core.Storage.ServerDirectory.Same(location.Root, shortcut.Root))
                    _ = local.FromHome(shortcut, ready);
                else _ = local.Scan(location.Root, watch: false);
                return;
            }
            if (location.Bound)
            {
                if (location.Manual) local.Suggest(Properties.Settings.Default.ServerFolder);
                if (location.Candidates.Length > 1) local.OfferServers(location.Candidates);
                else if (location.Manual) local.DetectedMissing();
                return;
            }
            var last = vault.Accounts.FirstOrDefault(p => !string.IsNullOrEmpty(p.LocalRoot));
            if (last != null) local.Suggest(last.LocalRoot);
        }

        private void OpenUtilities()
        {
            var extra = new StackPanel { MaxWidth = 580, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var action in page.Utilities())
            {
                var button = new Button { Content = action.Label, Padding = new Thickness(14,10,14,10),
                    Margin = new Thickness(0,4,0,4), HorizontalContentAlignment = HorizontalAlignment.Left };
                button.SetResourceReference(BackgroundProperty, "Card");
                button.Click += (_, _) => action.Run();
                extra.Children.Add(button);
            }
            OpenTool(extra, "GOOD");
        }

        private void OpenTool(FrameworkElement content, string section)
        {
            SectionBar.Visibility = Show(content is not PluginGuide);
            Section.ToolTip = Section.Text = section;
            Setup.Visibility = Visibility.Collapsed;
            Subpage.Visibility = Visibility.Visible;
            Tool.Content = content;
            Motion.Enter(Subpage);
            refresh();
        }

        internal void CloseTool()
        {
            (Tool.Content as IDisposable)?.Dispose();
            Tool.Content = null;
            Subpage.Visibility = Visibility.Collapsed;
            Setup.Visibility = Visibility.Visible;
            Motion.Enter(Setup, -5);
            RefreshSession();
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            resendTimer.Stop();
            request?.Cancel();
            (Tool.Content as IDisposable)?.Dispose();
            shen?.Dispose();
        }

        private sealed class InputError : Exception { internal InputError(string text) : base(text) { } }
    }
}
