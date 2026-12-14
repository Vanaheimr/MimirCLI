/*
 * Copyright (c) 2010-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of Vanaheimr MimirCLI <https://www.github.com/Vanaheimr/MimirCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using org.GraphDefined.Vanaheimr.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// The other servers this one replicates with: who they are, how far the
    /// replication from each is, and one more or one less.
    /// </summary>
    public class PeerCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                             ICLICommand
    {

        #region Data

        public const String CommandName = "peer";

        private static readonly String[] subcommands = [ "list", "add", "remove", "sync" ];

        #endregion

        #region Suggest(Arguments)

        public override IEnumerable<SuggestionResponse> Suggest(String[] Arguments)
        {

            if (Arguments.Length == 1)
                return MimirCLI.Is(CommandName, Arguments[0])
                           ? MimirCLI.CompleteNext   (CommandName, subcommands)
                           : MimirCLI.CompleteCommand(CommandName, Arguments[0]);

            if (!MimirCLI.Is(CommandName, Arguments[0]))
                return [];

            var what   = Arguments[1].ToLowerInvariant();
            var names  = cli.Server.Replication.Peers.All.Select(peer => peer.Name).ToArray();

            if (Arguments.Length == 2)
                return what == "remove"
                           ? MimirCLI.CompleteNext($"{CommandName} remove", names)
                           : MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands);

            if (Arguments.Length == 3 && what == "remove")
                return MimirCLI.CompleteWord($"{CommandName} remove", Arguments[2], names);

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override async Task<String[]> Execute(String[]           Arguments,
                                                     CancellationToken  CancellationToken)
        {

            var server       = cli.Server;
            var replication  = server.Replication;
            var peers        = replication.Peers;
            var what         = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            try
            {

                switch (what)
                {

                    case "list" when Arguments.Length <= 2:
                    {

                        var lines = new List<String> {
                                        $"This server is node {replication.NodeId}, at {server.URL}" +
                                        (server.CertificateFingerprint is String own ? $", certificate {own}." : ".")
                                    };

                        if (peers.All.Count == 0)
                        {
                            lines.Add($"It replicates with nobody: 'peer add <name> <url>' adds another server, in {peers.FilePath}.");
                            return [ .. lines ];
                        }

                        lines.Add($"{peers.All.Count} peer(s) in {peers.FilePath}:");

                        foreach (var status in replication.Status())
                            lines.Add($"  {Describe(status)}");

                        return [ .. lines ];

                    }

                    case "add" when Arguments.Length is >= 4 and <= 6:
                    {

                        var name = Arguments[2];

                        if (!Uri.TryCreate(Arguments[3], UriKind.Absolute, out var url) || (url.Scheme != "https" && url.Scheme != "http"))
                            return [ $"'{Arguments[3]}' is no http(s) URL: give the one the other server's banner shows, e.g. https://files-b.example.org:8443/." ];

                        var made         = Arguments.Length < 5;
                        var secret       = made ? Peers.NewSecret() : Arguments[4];
                        var fingerprint  = Arguments.Length == 6 ? Arguments[5].Replace(":", "") : null;

                        var peer = peers.Add(name, url, secret, fingerprint);

                        server.Logger.Log(LogLevel.Info, $"{cli.Who} added the peer {peer.Name} at {peer.Url}.");

                        var lines = new List<String> { $"{peer.Name} at {peer.Url} is a peer now{(peer.Certificate is not null ? $", with the certificate {peer.Certificate}" : "")}." };

                        if (url.Scheme == "http")
                            lines.Add("Its changes come over plain HTTP: the secret and every file cross the network in the clear. Use https outside a test.");

                        if (made)
                        {
                            lines.Add("On that server, give this server with the same secret - it is shown only now:");
                            lines.Add($"  peer add <name of this server> {server.URL} {secret}" +
                                      (server.CertificateSelfSigned && server.CertificateFingerprint is String own ? $" {own}" : ""));
                        }

                        return [ .. lines ];

                    }

                    case "remove" when Arguments.Length == 3:

                        if (!peers.Remove(Arguments[2]))
                            return [ $"There is no peer '{Arguments[2]}'." ];

                        server.Logger.Log(LogLevel.Info, $"{cli.Who} removed the peer {Arguments[2]}.");

                        return [ $"{Arguments[2]} is no peer any more: nothing goes to or comes from it. What it sent stays." ];

                    case "sync" when Arguments.Length == 2:
                    {

                        if (peers.All.Count == 0)
                            return [ "There are no peers to ask." ];

                        var applied = await replication.SyncAsync(CancellationToken);

                        return [
                            $"{applied} change(s) of the peers applied here.",
                            .. replication.Status().Select(status => $"  {Describe(status)}")
                        ];

                    }

                    default:
                        return [ $"Usage: {Help()}" ];

                }

            }
            catch (Exception e) when (e is ArgumentException or HttpRequestException or ReplicationRetryException or InvalidDataException or OperationCanceledException)
            {
                return [ e.Message.Split(" (Parameter")[0] ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | add <name> <url> [<secret> [<certificate sha-256>]] | remove <name> | sync] - " +
                "the other servers this one replicates with: the private directories, the mounts both have, the logins, SSH keys and links. " +
                "Without a secret one is made up, to be given to the other server";

        #endregion

        #region (private static) Describe(Status)

        private static String Describe(PeerStatus Status)

            => $"{Status.Name,-12} {Status.Url}  " +
               (Status.NodeId is String node ? $"node {node}, " : "") +
               $"at {Status.Cursor}" +
               (Status.Behind > 0 ? $", {Status.Behind} behind" : "") +
               (Status.LastContact is DateTimeOffset contact ? $", last answer {contact.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : ", no answer yet") +
               $", {Status.Applied} applied, {Status.Conflicts} conflict(s)" +
               (Status.LastError is String error ? $" - {error}" : "");

        #endregion

    }

}
