/**
 *  Grasscutter Tools
 *  Copyright (C) 2022 jie65535
 *
 *  This program is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU Affero General Public License as published
 *  by the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  This program is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Affero General Public License for more details.
 *
 *  You should have received a copy of the GNU Affero General Public License
 *  along with this program.  If not, see <https://www.gnu.org/licenses/>.
 *
 **/

using System.Threading.Tasks;

using GrasscutterTools.DispatchServer.Model;
using System;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json;

namespace GrasscutterTools.DispatchServer
{
    internal static class DispatchServerAPI
    {
        private static readonly HttpClient StatusClient = new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(3),
            MaxResponseContentBufferSize = 512 * 1024
        };

        public static async Task<ServerStatus> QueryServerStatus(string host, CancellationToken cancellation = default)
        {
            using var http = await StatusClient.GetAsync(host + "/status/server", cancellation).ConfigureAwait(false);
            http.EnsureSuccessStatusCode();
            var json = await http.Content.ReadAsStringAsync().ConfigureAwait(false);
            var response = JsonConvert.DeserializeObject<ServerStatusResponse>(json, new JsonSerializerSettings { MaxDepth = 24 });
            return response?.Status;
        }
    }
}