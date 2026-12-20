// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using Google.Protobuf;

namespace GrasscutterTools.Modern
{
    /// <summary>Open-Shen admin_api.proto CalendarEntry / CalendarKey and feature-gacha's BannerOverridesBin.</summary>
    internal static class ShenCalendar
    {
        private static ByteString Message(Action<CodedOutputStream> write)
        {
            using var buffer = new MemoryStream();
            using var writer = new CodedOutputStream(buffer, true);
            write(writer);
            writer.Flush();
            return ByteString.CopyFrom(buffer.GetBuffer(), 0, (int)buffer.Length);
        }

        internal static byte[] Encode(string region, ShenSchedule entry, bool remove)
        {
            var item = Message(writer =>
            {
                writer.WriteRawTag(8);
                writer.WriteEnum(2); // CALENDAR_KIND_GACHA_BANNER
                writer.WriteRawTag(16);
                writer.WriteUInt32(entry.Id);
                if (remove) return;
                writer.WriteRawTag(24);
                writer.WriteUInt32(entry.Banner);
                writer.WriteRawTag(32);
                writer.WriteUInt64((ulong)entry.Start);
                writer.WriteRawTag(40);
                writer.WriteUInt64((ulong)entry.End);
                if (entry.Five.Length + entry.Four.Length == 0) return;
                writer.WriteRawTag(58);
                writer.WriteBytes(Message(payload =>
                {
                    void Items(byte tag, int[] items)
                    {
                        if (items.Length == 0) return;
                        payload.WriteRawTag(tag);
                        payload.WriteBytes(Message(ids =>
                        {
                            foreach (int id in items) ids.WriteUInt32((uint)id);
                        }));
                    }
                    Items(10, entry.Five);
                    Items(18, entry.Four);
                }));
            });
            return Message(request =>
            {
                if (region.Length != 0) { request.WriteRawTag(10); request.WriteString(region); }
                request.WriteRawTag(18);
                request.WriteBytes(item);
            }).ToByteArray();
        }
    }
}
