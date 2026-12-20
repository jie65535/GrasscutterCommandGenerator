// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GrasscutterTools.Core.Operations
{
    internal enum BatchStatus { Completed, Stopped, Denied, Rejected, Failed }

    /// <summary>Executes a snapshot of the reviewed commands through a single sender.</summary>
    /// <remarks>Connection checks and progress callbacks run on the caller's context in command order.</remarks>
    internal sealed class CommandBatch
    {
        private readonly string[] commands;
        private readonly Func<string, Task<string>> send;
        private readonly Func<bool> connected;
        private int started;

        internal CommandBatch(string[] commands, Func<string, Task<string>> send, Func<bool> connected)
        {
            this.commands = (string[])commands.Clone();
            this.send = send;
            this.connected = connected;
        }

        internal async Task<(BatchStatus Status, int Replied, Exception? Error)> RunAsync(
            Func<bool> stop, Func<string, bool> denied,
            Action<int, string> sending, Action<int, string, string, bool> received, Func<string, bool>? rejected = null)
        {
            if (Interlocked.Exchange(ref started, 1) != 0)
                throw new InvalidOperationException("This batch has already been started.");

            for (int i = 0; i < commands.Length; i++)
            {
                if (!connected() || (i > 0 && stop())) return (BatchStatus.Stopped, i, null);
                string command = commands[i];
                sending(i + 1, command);
                // UI callbacks can dispatch a connection change synchronously.
                if (!connected()) return (BatchStatus.Stopped, i, null);
                string reply;
                try
                {
                    reply = await send(command.TrimStart('/'));
                }
                catch (Exception error)
                {
                    // There may be no reply even if the server applied this command.
                    // Never retry an uncertain request here.
                    return (BatchStatus.Failed, i, error);
                }
                bool refused = denied(reply);
                received(i + 1, command, reply, refused);
                if (refused) return (BatchStatus.Denied, i + 1, null);
                if (rejected?.Invoke(reply) == true) return (BatchStatus.Rejected, i + 1, null);
            }
            return (BatchStatus.Completed, commands.Length, null);
        }
    }
}
