// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Utils;
using Newtonsoft.Json;

namespace GrasscutterTools.Modern
{
    internal sealed class ShenSchedule
    {
        // The Open-Shen CLI's default --end, 2031-01-01 UTC.
        internal const long DefaultEnd = 1924992000000;
        public uint Id { get; set; }
        public uint Banner { get; set; }
        public long Start { get; set; }
        public long End { get; set; }
        public int[] Five { get; set; } = Array.Empty<int>();
        public int[] Four { get; set; } = Array.Empty<int>();
        public string Label { get; set; }
        public bool Unconfirmed { get; set; }
        public bool Removed { get; set; }

        [JsonIgnore] public string Caption => $"#{Id}   ·   " + (Unconfirmed ? UiText.Wishes.Unconfirmed :
            Removed ? UiText.Wishes.Closed : End <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            ? UiText.Wishes.Expired : EndText(End));

        internal static string EndText(long end) => DateTimeOffset.FromUnixTimeMilliseconds(end)
            .ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        internal static long ParseEnd(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return DefaultEnd;
            if (!DateTime.TryParseExact(text.Trim(), new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) ||
                TimeZoneInfo.Local.IsInvalidTime(local) || TimeZoneInfo.Local.IsAmbiguousTime(local))
                throw new ArgumentException(UiText.Wishes.BadTime);
            return new DateTimeOffset(local).ToUnixTimeMilliseconds();
        }

        internal void Validate(bool remove)
        {
            if (Id is 0 or 803 or 893) throw new ArgumentException(UiText.Wishes.BadSchedule);
            if (remove) return;
            if (Banner == 0 || Five == null || Four == null || Five.Concat(Four).Any(id => id <= 0))
                throw new ArgumentException(UiText.Wishes.BadUp);
            if (Start < 0 || End <= Start || End <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                throw new ArgumentException(UiText.Wishes.BadTime);
        }
    }

    /// <summary>The admin API has no calendar read method. Keep only local receipts, scoped to the server and region.</summary>
    internal sealed class ShenScheduleBook
    {
        private readonly string path;
        internal List<ShenSchedule> Items { get; private set; } = new();

        internal ShenScheduleBook(ShenClient session, string root)
        {
            using var hash = SHA256.Create();
            string scope = session.Endpoint.AbsoluteUri + "\n" + session.Region + "\n" + root?.TrimEnd('\\', '/').ToUpperInvariant();
            string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(scope))).Replace("-", "");
            path = Common.GetAppDataFile("ShenBanners-" + key + ".json");
        }

        internal void Read()
        {
            if (!File.Exists(path)) return;
            var rows = JsonConvert.DeserializeObject<List<ShenSchedule>>(File.ReadAllText(path));
            if (rows == null || rows.Any(r => r == null || r.Id == 0 || r.Five == null || r.Four == null ||
                r.End < 0 || r.End > 253402214400000L) || rows.Select(r => r.Id).Distinct().Count() != rows.Count)
                throw new InvalidDataException();
            Items = rows;
        }

        internal uint NewId(ShenBannerPack pack)
        {
            uint id;
            do id = (BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0) & 0x3fffffff) + 1000000;
            while (Items.Any(r => r.Id == id) || pack.Permanent.Contains(id));
            return id;
        }

        internal void Save(ShenSchedule entry)
        {
            var next = new[] { entry }.Concat(Items.Where(r => r.Id != entry.Id)).ToList();
            AtomicFile.WriteText(path, JsonConvert.SerializeObject(next, Formatting.Indented));
            Items = next;
        }
    }
}
