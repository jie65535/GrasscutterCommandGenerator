// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using GrasscutterTools.Modern;
using GrasscutterTools.OpenCommand;

namespace GrasscutterTools.Servers
{
    // A short-lived snapshot for one batch. Never use a newly connected endpoint
    // in place of the sender selected before the confirmation dialog.
    internal readonly struct OperationSession
    {
        internal OperationTarget Target { get; }
        internal object Endpoint { get; }
        private readonly object login;
        internal OpenCommandAPI Http => Endpoint as OpenCommandAPI;
        internal bool Native => Target.Family == ServerFamily.OpenShen;

        internal OperationSession(OperationTarget target, object endpoint)
        {
            Target = target;
            Endpoint = endpoint;
            login = (endpoint as OpenCommandAPI)?.Login;
        }

        internal bool Connected => Native ? Endpoint is ShenClient :
            Target.UsesOpenCommand && Http?.CanInvoke == true && login == Http.Login && Http.PlayerUid == Target.PlayerUid;

        internal bool IsCurrent(OperationSession current) =>
            Connected && ReferenceEquals(Endpoint, current.Endpoint) && login == current.login &&
            Target.Family == current.Target.Family && Target.PlayerUid == current.Target.PlayerUid &&
            Target.ConsoleUid == current.Target.ConsoleUid;

        internal bool AllowsNativePreview(CommandOrigin origin, string[] commands) =>
            Native && origin?.Native == true && origin.Matches(Endpoint) &&
            (origin.Invocation is { } single ? commands.Length == 1 && commands[0] == single.Line
                : Target.AcceptsNativeBatch(commands));

        internal Task<string> SendAsync(string command) => Native
            ? ((ShenClient)Endpoint).ExecuteAsync(command, Target.PlayerUid)
            : Http.Invoke(command);
    }
}
