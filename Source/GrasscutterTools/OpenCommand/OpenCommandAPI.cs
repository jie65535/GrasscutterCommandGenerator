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

using System;
using System.Threading.Tasks;
using System.Threading;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Text;

using GrasscutterTools.Modern;
using GrasscutterTools.Utils;

using Newtonsoft.Json;

namespace GrasscutterTools.OpenCommand
{
    /// <summary>Manages OpenCommand discovery, authentication and command requests for one server.</summary>
    internal class OpenCommandAPI
    {
        public OpenCommandAPI(string host, string token = "")
        {
            Host = host.Trim().TrimEnd('/');
            API = Host + "/opencommand/api";
            Token = token;
            CanInvoke = !string.IsNullOrEmpty(token);
        }

        public string Host { get; }

        private readonly string API;

        /// <summary>
        /// Identifies the login by reference so pending requests and previews can detect
        /// an account change even when the classic UI reuses this client.
        /// </summary>
        internal object Login { get; private set; } = new();

        private string token;
        public string Token
        {
            get => token;
            set
            {
                if (token == value) return;
                Login = new object();
                SelectedFamily = ServerFamily.Grasscutter;
                CanInvoke = false;
                PlayerUid = 0;
                token = value;
            }
        }

        /// <summary>The UID associated with this login, or zero when no player identity is bound.</summary>
        internal uint PlayerUid { get; private set; }

        internal void RestorePlayerIdentity(uint uid)
        {
            if (!CanInvoke || PlayerUid == uid) return;
            Login = new object();
            SelectedFamily = ServerFamily.Grasscutter;
            PlayerUid = uid;
        }

        /// <summary>
        /// Indicates local readiness to send commands. A restored token may already
        /// have expired on the server.
        /// </summary>
        public bool CanInvoke { get; private set; }

        private Version version = new Version(1, 6, 1);

        public Version Version
        {
            get => version;
            private set
            {
                version = value;
                CanInvokeMultipleCmd = version >= new Version(1, 7);
            }
        }

        public bool CanInvokeMultipleCmd { get; private set; }

        internal string ReportedVersion { get; private set; }

        internal ServerFamily SelectedFamily { get; set; } = ServerFamily.Grasscutter;
        internal ServerFamily Dialect => DetectedFamily ?? SelectedFamily;
        internal ServerFamily? DetectedFamily { get; private set; }
        internal string GameVersion { get; private set; }

        internal void CopyDiscovery(OpenCommandAPI source)
        {
            if (Host != source.Host) return;
            DetectedFamily = source.DetectedFamily;
            GameVersion = source.GameVersion;
            Version = source.Version;
            ReportedVersion = source.ReportedVersion;
        }

        public async Task<bool> Ping(CancellationToken cancellation = default)
        {
            var response = await DoRequest("ping", null, cancellation);
            if (response.Data is not string str || string.IsNullOrWhiteSpace(str) || str.Length > 100)
                throw new InvalidDataException("OpenCommand ping");
            DetectedFamily = response.ServerFamily switch
            {
                "AstaPS" => ServerFamily.AstaPS,
                "LunaGC" => ServerFamily.LunaGC,
                "Grasscutter" => ServerFamily.Grasscutter,
                _ => null
            };
            GameVersion = Version.TryParse(response.GameVersion, out var game) ? game.ToString() : null;
            ReportedVersion = str;
            if (Version.TryParse(str, out var version)) Version = version;
            return true;
        }

        public async Task SendCode(int playerId, CancellationToken cancellation = default)
        {
            var login = Login;
            var response = await DoRequest("sendCode", playerId, cancellation);
            if (login != Login) throw new OperationCanceledException();
            if (response.Data is not string token || string.IsNullOrWhiteSpace(token))
                throw new InvalidDataException("sendCode");
            Token = token;
            CanInvoke = false;
            PlayerUid = (uint)playerId;
        }

        public async Task Verify(int code, CancellationToken cancellation = default)
        {
            var login = Login;
            await DoRequest("verify", code, cancellation);
            if (login != Login) throw new OperationCanceledException();
            CanInvoke = true;
        }

        /// <summary>Sends one command request and returns the plugin's text reply, if any.</summary>
        /// <exception cref="TimeoutException">
        /// The server may have applied the command. Check the result before retrying.
        /// </exception>
        public async Task<string> Invoke(string command)
        {
            var response = await DoRequest("command", command);
            return response.Data as string;
        }

        /// <summary>
        /// Sends a single POST without redirects or automatic retries. Discovery and
        /// code requests omit credentials. A 401 invalidates only the originating login.
        /// </summary>
        private async Task<Response> DoRequest(string action, object data = null, CancellationToken cancellation = default)
        {
            var login = Login;
            byte[] body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(
                new Request(action is "ping" or "sendCode" ? "" : Token, action, data)));
            var request = WebRequest.CreateHttp(API);
            request.AllowAutoRedirect = false;
            if (request.RequestUri.IsLoopback) request.Proxy = null;
            request.Method = "POST";
            request.ContentType = "application/json; charset=utf-8";
            request.ContentLength = body.Length;
            request.ServerCertificateValidationCallback = (_, _, _, errors) => errors == SslPolicyErrors.None;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var stop = timeout.Token.Register(request.Abort);
            Response response;
            try
            {
                using (var stream = await request.GetRequestStreamAsync().ConfigureAwait(false))
                    await stream.WriteAsync(body, 0, body.Length, timeout.Token).ConfigureAwait(false);
                using var http = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false);
                if (http.StatusCode != HttpStatusCode.OK) throw new InvokeException("HTTP " + (int)http.StatusCode, (int)http.StatusCode);
                using var input = http.GetResponseStream();
                using var buffer = new MemoryStream();
                byte[] chunk = new byte[8192];
                int read;
                while ((read = await input.ReadAsync(chunk, 0, chunk.Length, timeout.Token).ConfigureAwait(false)) != 0)
                {
                    if (buffer.Length + read > 4 * 1024 * 1024) throw new InvalidDataException("OpenCommand");
                    buffer.Write(chunk, 0, read);
                }
                response = JsonConvert.DeserializeObject<Response>(Encoding.UTF8.GetString(buffer.ToArray()),
                    new JsonSerializerSettings { MaxDepth = 32 });
                if (response == null || response.RetCode == 0) throw new InvalidDataException("OpenCommand");
            }
            catch (Exception) when (timeout.IsCancellationRequested)
            {
                cancellation.ThrowIfCancellationRequested();
                throw new TimeoutException("OpenCommand");
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse)
            {
                using var http = (HttpWebResponse)ex.Response;
                int status = (int)http.StatusCode;
                if (status == 401 && login == Login) Invalidate();
                throw new InvokeException("HTTP " + status, status);
            }
            if (response.RetCode == 401 && login == Login) Invalidate();
            if (response.RetCode != 200)
                throw new InvokeException(response.Message, response.RetCode);
            return response;
        }

        internal void RestorePlayerSession() => CanInvoke = !string.IsNullOrWhiteSpace(Token);

        internal void Invalidate()
        {
            Token = "";
            CanInvoke = false;
        }

        public class Request
        {
            public Request(string token, string action, object data)
            {
                Token = token;
                Action = action;
                Data = data;
            }

            [JsonProperty("token")]
            public string Token { get; set; }

            [JsonProperty("action")]
            public string Action { get; set; }

            [JsonProperty("data")]
            public object Data { get; set; }
        }

        public class Response
        {
            [JsonProperty("serverFamily")]
            public string ServerFamily { get; set; }

            [JsonProperty("gameVersion")]
            public string GameVersion { get; set; }

            [JsonProperty("retcode")]
            public int RetCode { get; set; }

            [JsonProperty("message")]
            public string Message { get; set; }

            [JsonProperty("data")]
            public object Data { get; set; }
        }

        internal class InvokeException : Exception
        {
            internal int Code { get; }
            public InvokeException(string message, int code = 0) : base(message) => Code = code;
        }
    }
}
