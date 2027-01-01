// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Grpc.Core;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal async Task RunShenBannerChecks()
        {
            await Task.Run(ShenRuntime.EnsureLoaded);
            await BannerRpc();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private async Task BannerRpc()
        {
            const string token = "0123456789abcdef0123456789abcdef";
            var marshaller = Marshallers.Create<byte[]>(x => x, x => x);
            Method<byte[], byte[]> Method(string name) => new(MethodType.Unary,
                "open_shen.admin.v1.AdminService", name, marshaller, marshaller);
            int sets = 0, removes = 0;
            var server = new Server
            {
                Ports = { new ServerPort("127.0.0.1", 0, ServerCredentials.Insecure) },
                Services = {
                    ServerServiceDefinition.CreateBuilder()
                    .AddMethod(Method("ListCommands"), (byte[] data, ServerCallContext ctx) =>
                        Task.FromResult(new byte[] { 10, 21, 10, 5 }.Concat(Encoding.ASCII.GetBytes("gacha"))
                            .Concat(new byte[] { 34, 12 }).Concat(Encoding.ASCII.GetBytes("gacha reload")).ToArray()))
                    .AddMethod(Method("SetCalendarEntries"), (byte[] data, ServerCallContext ctx) =>
                    {
                        ShenCheck(ctx.RequestHeaders.Single(h => h.Key == "authorization").Value == "Bearer " + token, "calendar auth");
                        if (++sets == 1)
                            ShenCheck(data.SequenceEqual(new byte[] { 10, 3, 100, 101, 118, 18, 26, 8, 2, 16, 233, 7, 24, 18, 32, 1, 40, 128, 192, 219, 147, 131, 56, 58, 8, 10, 2, 254, 7, 18, 2, 129, 8 }), "calendar region, times and packed UP lists");
                        if (sets == 3) throw new RpcException(new Status(StatusCode.PermissionDenied, "admin.activity.calendar"));
                        if (sets == 4) throw new RpcException(new Status(StatusCode.DeadlineExceeded, "fixture"));
                        return Task.FromResult(Array.Empty<byte>());
                    })
                    .AddMethod(Method("RemoveCalendarEntries"), (byte[] data, ServerCallContext ctx) =>
                    {
                        if (++removes == 1)
                            ShenCheck(data.SequenceEqual(new byte[] { 10, 3, 100, 101, 118, 18, 5, 8, 2, 16, 233, 7 }), "calendar key");
                        return Task.FromResult(Array.Empty<byte>());
                    })
                    .AddMethod(Method("RunCommand"), (byte[] data, ServerCallContext ctx) =>
                    {
                        ShenCheck(data.SequenceEqual(new byte[] { 10, 3, 100, 101, 118, 26, 12 }.Concat(Encoding.ASCII.GetBytes("gacha reload"))),
                            "reload has no player UID");
                        return Task.FromResult(new byte[] { 10, 2, 79, 75 });
                    }).Build()
                }
            };
            server.Start();
            try
            {
                string endpoint = "http://127.0.0.1:" + server.Ports.Single().BoundPort;
                using var client = new ShenClient(endpoint, token, "dev");
                await client.DiscoverAsync(default);
                var test = new ShenSchedule { Id = 1001, Banner = 18, Start = 1, End = ShenSchedule.DefaultEnd,
                    Five = new[] { 1022 }, Four = new[] { 1025 } };
                await client.ChangeBannerAsync(test, false);
                await client.ChangeBannerAsync(test, true);
                await ExpectShenFailure<ArgumentException>(() => client.ChangeBannerAsync(new ShenSchedule { Id = 803 }, true));
                ShenCheck(await client.ExecuteAsync("gacha reload") == "OK", "banner reload");
                using var other = new ShenClient(endpoint, token, "other");
                using var fixture = new BannerFixture();
                string pack = Path.Combine(fixture.Root, "pack", "7.2");
                string manifest = Path.Combine(pack, "pack.toml");
                File.WriteAllText(manifest, "[pack]\nclient_version = \"7.3.0\"  # release\n");
                ShenCheck(ShenBannerPack.Read(fixture.Root).Banners.Any(b => b.Id == 316) &&
                    ShenBannerPack.Read(Path.Combine(pack, "Server")).Skipped == 0, "7.3 panels follow the manifest");
                File.WriteAllText(manifest, "[pack]\nclient_version = '7.2.0'\n");
                ShenCheck(ShenBannerPack.Read(pack).Banners.All(b => b.Id != 316), "7.2 panels remain filtered");
                ShenClient current = client;
                using var view = new ShenBanners(client, fixture.Root, () => current);
                await view.CheckAsync(fixture.Root, () => current = other);
                ShenCheck(sets == 4 && removes == 2, "no unexpected retries or requests after switching");
                var separate = new ShenScheduleBook(other, fixture.Root);
                separate.Read();
                ShenCheck(separate.Items.Count == 0, "separate regions");
            }
            finally { await server.ShutdownAsync(); }
        }

        internal async Task ReviewShenBanners(Action<FrameworkElement> capture)
        {
            using var fixture = new BannerFixture();
            using var client = new ShenClient("http://127.0.0.1:22400", new string('a', 32), "dev");
            using var panel = new ShenBanners(client, null, () => client);
            var window = new StudioWindow(this, form.Home.EditorTitles.First(),
                OnlineIcons.BundledThumbnail(HomeIcon(null, "Wish")), panel)
                { Left = -4000, Top = -3000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false };
            try
            {
                window.Show();
                await panel.LoadPack(fixture.Root);
                panel.ReviewFixture();
                foreach (int width in new[] { 910, 1150 })
                {
                    window.Width = width;
                    window.Height = width == 910 ? 545 : 790;
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    await Task.Delay(230);
                    capture((FrameworkElement)window.Content);
                }
            }
            finally { window.Close(); }
        }
    }

    internal sealed class BannerFixture : IDisposable
    {
        internal readonly string Root = Path.Combine(Path.GetTempPath(), "GcTools-banner-" + Guid.NewGuid());

        internal BannerFixture()
        {
            string dir = Directory.CreateDirectory(Path.Combine(Root, "pack", "7.2", "Server")).FullName;
            File.WriteAllText(Path.Combine(Root, "open-shen.toml"), "[resources]\npath = \"pack/7.2\"\n");
            void Write(string name, object data) =>
                File.WriteAllText(Path.Combine(dir, name + ".json"), JsonConvert.SerializeObject(data));
            var pools = new List<object>();
            var rules = new List<object>();
            var banners = new List<object>();
            void Row(int id, int[] five, int[] four, bool weapons = false)
            {
                string kind = weapons ? "WEAPON" : "AVATAR";
                var up = new[] {
                    new { itemParentType = "GACHA_ITEM_PARENT_S5", itemList = five },
                    new { itemParentType = "GACHA_ITEM_PARENT_S4", itemList = four }
                };
                banners.Add(new { id, gachaType = "GACHA_TYPE_ACTIVITY_" + kind, gachaPoolId = id,
                    gachaProbRuleId = id, gachaUpConfig = up, gachaPrefabPath = "GachaShowPanel_A" + id.ToString("000") });
                string type = "GACHA_ITEM_" + kind + "_S";
                rules.Add(new { gachaProbRuleId = id, itemTypes = new[] { new { gachaItemType = type + 5 }, new { gachaItemType = type + 4 } } });
                foreach (var rank in new[] { 5, 4 })
                {
                    int[] extra = weapons ? rank == 5 ? new[] { 11512, 11517 } : new[] { 11402, 11403 } :
                        rank == 5 ? new[] { 1022, 1003, 1029 } : new[] { 1025, 1034, 1043, 1014, 1027 };
                    foreach (int itemId in (rank == 5 ? five : four).Union(extra))
                        pools.Add(new { poolId = id, itemId, itemType = type + rank, weight = 1 });
                }
            }
            Row(18, new[] { 1029 }, new[] { 1025, 1034, 1043 });
            Row(19, new[] { 1022 }, new[] { 1014, 1025, 1027 });
            Row(20, new[] { 11501, 15502 }, new[] { 11405, 12405, 13401, 14401, 15405 }, true);
            Row(190, new[] { 1095 }, new[] { 1034, 1045, 1092 });
            Row(316, new[] { 1029 }, new[] { 1014 });
            banners.Add(new { id = 16, permanentScheduleId = 803 });
            banners.Add(new { id = 22, permanentScheduleId = 893 });
            Write("GachaPool", pools);
            Write("GachaProbRuleConfig", rules);
            Write("GachaScheduleConfig", banners);
        }

        public void Dispose() => Directory.Delete(Root, true);
    }

    internal partial class ShenBanners
    {
        internal void ReviewFixture()
        {
            Folder.Text = @"D:\Open-Shen\pack\7.2\Server";
            Reload.Visibility = Visibility.Visible;
            HistoryNote.Visibility = Visibility.Collapsed;
            History.ItemsSource = new[] { new ShenSchedule { Id = 1001, Label = rows[2].Name, End = ShenSchedule.DefaultEnd } };
        }

        internal async Task CheckAsync(string root, Action switchSession)
        {
            static void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException("Shen banners " + name);
            }
            await LoadPack(root);
            Check(rows.Length == 4 && pack.Skipped == 1 && Reload.Visibility == Visibility.Visible, "resource pack and command discovery " + Status.Text);
            Kind.SelectedIndex = 2;
            Check(Banners.Items.Count == 1 && selected.Banner.Type == 302, "weapon filter");
            Kind.SelectedIndex = 0;
            Search.Text = "4.7";
            Check(selected?.Banner.Id == 190, "version from wish history");
            Search.Text = "1029";
            Check(selected?.Banner.Id == 18 && editors.Count == 4, "featured item search");
            Schedule.Text = "893";
            try { Draft(true); throw new Exception("permanent"); }
            catch (ArgumentException) { }
            Schedule.Clear();
            editors[0].SelectedValue = 1022;
            editors[1].SelectedValue = 1014;
            editors[2].SelectedValue = 1014;
            try { Draft(false); throw new Exception("duplicate UP"); }
            catch (ArgumentException) { }
            editors[2].SelectedValue = 1034;
            var draft = Draft(false);
            Check(draft.Id > 1000 && draft.Five.Single() == 1022 && draft.Four[0] == 1014, "UP overrides");
            Check(!selected.Banner.Accepts(new[] { 1014 }, draft.Four), "wrong rarity");
            Check(!selected.Banner.Accepts(new[] { 9999999 }, draft.Four), "not in this pool");
            var banner = selected.Banner;
            var savedPool = banner.Pool;
            banner.Pool = savedPool.Where(i => i.Stars != 5 || i.Id == 1022).ToArray();
            Check(!banner.Accepts(draft.Five, draft.Four), "no remaining non-featured draw");
            banner.Pool = savedPool;
            await Send(draft);
            var read = new ShenScheduleBook(session, root);
            read.Read();
            Check(read.Items.Single().Id == draft.Id && Schedule.Text == draft.Id.ToString(), "persist and recall");
            End.Text = DateTime.Now.AddDays(3).ToString("yyyy-MM-dd HH:mm");
            var updated = Draft(false);
            Check(updated.Id == draft.Id && updated.End != draft.End, "update end time");
            try { await Send(updated); throw new Exception("access denied"); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("admin.activity.calendar")) { }
            Check(!book.Items.Single().Unconfirmed, "denial preserves old schedule");
            await Send(updated);
            Check(book.Items.Single().Unconfirmed, "uncertain write");
            await Send(Draft(true));
            Check(book.Items.Single().Removed && Schedule.Text == "", "remove by key");
            History.SelectedIndex = 0;
            Check(Draft(false).Id != draft.Id, "fresh schedule on rerun");
            switchSession();
            await Send(Draft(false));
            Check(Status.Text == UiText.Wishes.SessionChanged, "session guard");
            await LoadPack(Path.Combine(root, "missing"));
            Check(rows.Length == 4 && Status.Text == UiText.Wishes.PackError, "failed read preserves list");
        }
    }
}
