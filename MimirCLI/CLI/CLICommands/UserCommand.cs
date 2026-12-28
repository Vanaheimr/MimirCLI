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
    /// The logins: list them, add one, give one a new password, put one into
    /// groups, give one SSH keys, set how much one may keep, remove one.
    /// </summary>
    /// <remarks>
    /// Without a password one is made up and shown once. That is the way to
    /// prefer: a password typed here stays in the history of this command
    /// line, and 'history' shows it to whoever comes to the console next.
    /// A public key is no secret: it can be pasted here as it is.
    /// </remarks>
    /// <param name="CLI">The command line.</param>
    public class UserCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                             ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "user";

        private static readonly String[] subcommands = [ "list", "add", "passwd", "groups", "keys", "passkeys", "totp", "quota", "remove" ];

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

            var what          = Arguments[1].ToLowerInvariant();
            var needsAccount  = what is "passwd" or "groups" or "keys" or "passkeys" or "totp" or "quota" or "remove";

            if (Arguments.Length == 2)
                return needsAccount
                           ? MimirCLI.CompleteNext($"{CommandName} {what}", Logins())
                           : MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands);

            if (Arguments.Length == 3 && needsAccount)
                return Logins().Contains(Arguments[2]) && what is "keys" or "totp"
                           ? MimirCLI.CompleteNext($"{CommandName} {what} {Arguments[2]}", what == "keys" ? [ "add", "remove" ] : [ "new", "remove" ])
                           : MimirCLI.CompleteWord($"{CommandName} {what}", Arguments[2], Logins());

            if (Arguments.Length == 4 && what == "passkeys")
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]}", Arguments[3], [ "remove" ]);

            if (Arguments.Length == 4 && what == "totp")
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]}", Arguments[3], [ "new", "remove" ]);

            if (Arguments.Length == 4 && what == "quota")
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]}", Arguments[3], [ "none" ]);

            if (Arguments.Length == 4 && what == "keys")
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]}", Arguments[3], [ "add", "remove" ]);

            if (Arguments.Length == 5 && what == "keys" && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase))
                return MimirCLI.CompleteWord($"{CommandName} {what} {Arguments[2]} remove", Arguments[4],
                                             cli.Server.SSHKeys.Of(Arguments[2]).Select(key => key.PublicKey.Sha256Fingerprint));

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)

            => Run(Arguments, CancellationToken);

        private async Task<String[]> Run(String[]           Arguments,
                                         CancellationToken  CancellationToken)
        {

            var accounts  = cli.Server.Accounts;
            var what      = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            try
            {

                switch (what)
                {

                    case "list" when Arguments.Length <= 2:

                        if (accounts.Count == 0)
                            return [ $"No logins in {accounts.FilePath}: nobody can sign in. 'user add <name>' adds one." ];

                        return [
                            $"{accounts.Count} login(s) in {accounts.FilePath}:",
                            .. accounts.All.Select(account => $"  {account.Login,-20} " +
                                                              (account.Groups.Count > 0 ? String.Join(" ", account.Groups.Select(group => $"@{group}")) : "no groups") +
                                                              (account.Quota is Int64 quota ? $"  quota {Sizes.Format(quota)}" : "") +
                                                              (account.Password is null ? "  <- no password, cannot sign in" : ""))
                        ];

                    case "add" when Arguments.Length is 3 or 4:
                    {

                        var login     = Arguments[2];
                        var madeUp    = Arguments.Length == 3;
                        var password  = madeUp ? MimirInstance.MakeUpPassword() : Arguments[3];

                        accounts.Add(login, password);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} added the login '{login}'.");

                        return [
                            madeUp
                                ? $"'{login}' has the password '{password}' - shown this once."
                                : $"'{login}' has the password you gave it. It is in this command line's history as well.",
                            $"Its private directory is {Path.Combine(cli.Server.FileSystem.HomesDirectory ?? "", login)}, made at its first sign-in."
                        ];

                    }

                    case "passwd" when Arguments.Length is 3 or 4:
                    {

                        var login     = Arguments[2];
                        var madeUp    = Arguments.Length == 3;
                        var password  = madeUp ? MimirInstance.MakeUpPassword() : Arguments[3];

                        accounts.SetPassword(login, password);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} gave the login '{login}' a new password.");

                        return [ madeUp
                                     ? $"'{login}' has the password '{password}' now - shown this once."
                                     : $"'{login}' has the password you gave it now. It is in this command line's history as well.",
                                 "Every browser it was signed in with is signed out; sessions over SSH, signed in with a key, go on." ];

                    }

                    case "groups" when Arguments.Length >= 3:
                    {

                        var login = Arguments[2];

                        if (Arguments.Length == 3)
                            return accounts.Find(login) is Account account
                                       ? [ account.Groups.Count > 0
                                               ? $"'{login}' is in {String.Join(" ", account.Groups.Select(group => $"@{group}"))}."
                                               : $"'{login}' is in no group." ]
                                       : [ $"There is no login '{login}'." ];

                        var changed = accounts.SetGroups(login, Arguments[3..]);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} put the login '{login}' into {String.Join(" ", changed.Groups.Select(group => $"@{group}"))}.");

                        return [ $"'{login}' is in {String.Join(" ", changed.Groups.Select(group => $"@{group}"))} now - and in no other group." ];

                    }

                    case "keys" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is not Account account)
                            return [ $"There is no login '{login}'." ];

                        var keys  = cli.Server.SSHKeys.Of(login);

                        if (keys.Count == 0)
                            return [ $"'{login}' has no SSH key. 'user keys {login} add <public key>' gives it one." +
                                     (account.IsIn(Configuration.AdminGroup) ? "" : $" Only the logins of @{Configuration.AdminGroup} get the command line over SSH.") ];

                        return [
                            $"'{login}' has {keys.Count} SSH key(s):",
                            .. keys.Select(key => $"  {key.PublicKey.Sha256Fingerprint}  {key.PublicKey.Algorithm}" +
                                                  (key.PublicKey.Comment.Length > 0 ? $"  {key.PublicKey.Comment}" : "") +
                                                  (key.Options.Count > 0 ? $"  [{String.Join(",", key.Options)}]" : "")),
                            .. account.IsIn(Configuration.AdminGroup)
                                   ? Array.Empty<String>()
                                   : [ $"They let it in to its files over SFTP; it is not in @{Configuration.AdminGroup}, so not to the command line." ]
                        ];

                    }

                    case "keys" when Arguments.Length >= 5 && Arguments[3].Equals("add", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is not Account account)
                            return [ $"There is no login '{login}'." ];

                        if (!cli.Server.SSHKeys.TryAuthorize(login, String.Join(" ", Arguments[4..]), out var added, out var refused))
                            return [ $"Not added: {refused}" ];

                        if (added.Count == 0)
                            return [ $"'{login}' has that key already." ];

                        foreach (var fingerprint in added)
                            cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} gave the login '{login}' the SSH key {fingerprint}.");

                        return [ $"'{login}' may sign in over SSH with {String.Join(", ", added)} now" +
                                 (account.IsIn(Configuration.AdminGroup) ? " - to its files over SFTP, and to the command line." : $" - to its files over SFTP; the command line is for @{Configuration.AdminGroup}.") ];

                    }

                    case "keys" when Arguments.Length == 5 && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        // The server ends the sessions the key let in while the key is
                        // taken away: those of the login that ran before, and do not now.
                        var running = cli.Server.SSH?.Sessions.Where(session => session.Login == login && session.EndedBecause is null).ToArray() ?? [];

                        if (!cli.Server.SSHKeys.Remove(login, Arguments[4]))
                            return [ $"'{login}' has no key {Arguments[4]}. 'user keys {login}' lists its keys." ];

                        var ended = running.Count(session => session.EndedBecause is not null);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} took the SSH key {Arguments[4]} from the login '{login}'.");

                        return [ $"Took {Arguments[4]} from '{login}'" +
                                 ended switch {
                                     0 => "; no session over SSH was signed in with it.",
                                     1 => "; the session over SSH it signed in with is ended.",
                                     _ => $"; the {ended} sessions over SSH it signed in with are ended."
                                 } ];

                    }

                    case "passkeys" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is null)
                            return [ $"There is no login '{login}'." ];

                        var passkeys = cli.Server.Passkeys.Of(login);

                        return passkeys.Count == 0
                                   ? [ $"'{login}' has no passkeys. They are added in the browser, by whoever signs in with them." ]
                                   : [ $"{passkeys.Count} passkey(s) of '{login}':",
                                       .. passkeys.Select(passkey => $"  {passkey.Passkey.Name} for {passkey.Domain}, since {passkey.Passkey.CreatedAt.ToLocalTime():yyyy-MM-dd}" +
                                                                     (passkey.Passkey.LastUsedAt is DateTimeOffset used ? $", last used {used.ToLocalTime():yyyy-MM-dd}" : ", never used")) ];

                    }

                    case "passkeys" when Arguments.Length == 4 && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase):
                    {

                        var login    = Arguments[2];
                        var removed  = cli.Server.Passkeys.RemoveAll(login);

                        if (removed == 0)
                            return [ $"'{login}' has no passkeys." ];

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} took {removed} passkey(s) from the login '{login}'.");

                        return [ $"Took {removed} passkey(s) from '{login}', and signed out the browsers that signed in with them." ];

                    }

                    case "totp" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is null)
                            return [ $"There is no login '{login}'." ];

                        return [ cli.Server.Totp.Of(login) is not null
                                     ? $"'{login}' has a one-time password secret: a client signs in with time-based one-time passwords of it - over HTTPS, and over SSH. " +
                                       $"'user totp {login} new' makes another one in its place; 'user totp {login} remove' takes it away."
                                     : $"'{login}' has no one-time password secret. 'user totp {login} new' makes one." ];

                    }

                    case "totp" when Arguments.Length == 4 && Arguments[3].Equals("new", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is null)
                            return [ $"There is no login '{login}'." ];

                        var had    = cli.Server.Totp.Of(login) is not null;
                        var config = cli.Server.Totp.Generate(login);

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} made a new one-time password secret for the login '{login}'.");

                        return [
                            $"A new one-time password secret for '{login}'" + (had ? ", in place of the one it had: what signed in with that does not any more." : ".") +
                            " It is shown this once - hand it over the way a password is handed over:",
                            "",
                            $"  {config.SharedSecret}",
                            "",
                            $"A sync client takes it with 'account {login} --totp', and asks for it. What goes over the network is made of it anew every " +
                            "30 seconds, and is good for a minute and a half at most. The other servers get it with the replication."
                        ];

                    }

                    case "totp" when Arguments.Length == 4 && Arguments[3].Equals("remove", StringComparison.OrdinalIgnoreCase):
                    {

                        var login = Arguments[2];

                        if (!cli.Server.Totp.Remove(login))
                            return [ $"'{login}' has no one-time password secret." ];

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} took the one-time password secret from the login '{login}'.");

                        return [ $"Took the one-time password secret from '{login}': its one-time passwords sign in nowhere any more." ];

                    }

                    case "quota" when Arguments.Length is 3 or 4:
                    {

                        var login = Arguments[2];

                        if (accounts.Find(login) is not Account account)
                            return [ $"There is no login '{login}'." ];

                        Int64? quota = account.Quota;

                        if (Arguments.Length == 4)
                        {

                            if (Arguments[3].Equals("none", StringComparison.OrdinalIgnoreCase))
                                quota = null;

                            else if (Sizes.TryParse(Arguments[3], out var bytes))
                                quota = bytes;

                            else
                                return [ $"'{Arguments[3]}' is no size: 500M, 10G, 1.5T - or 'none' for as much as the disk holds." ];

                            accounts.SetQuota(login, quota);

                            cli.Server.Logger.Log(LogLevel.Info, quota is Int64 set
                                                                     ? $"{cli.Who} gave the login '{login}' a quota of {Sizes.Format(set)}."
                                                                     : $"{cli.Who} took the quota of the login '{login}' away.");

                        }

                        var used = await cli.Server.FileSystem.Quotas.UsedAsync(login, CancellationToken);

                        return [ quota is Int64 limit
                                     ? $"'{login}' may keep {Sizes.Format(limit)} in its private directory, and keeps {Sizes.Format(used)} there ({Percent(used, limit)})." +
                                       (used > limit ? " That is more: it can replace and remove files, and add none until it is less." : "")
                                     : $"'{login}' may keep as much in its private directory as the disk holds, and keeps {Sizes.Format(used)} there." ];

                    }

                    case "remove" when Arguments.Length == 3:
                    {

                        var login = Arguments[2];

                        if (!accounts.Remove(login))
                            return [ $"There is no login '{login}'." ];

                        var keys    = cli.Server.SSHKeys.RemoveAll(login);
                        var totp    = cli.Server.Totp.Remove(login);
                        var passkeys = cli.Server.Passkeys.RemoveAll(login);
                        var shares  = cli.Server.Shares.RemoveAll(login);
                        var locks   = cli.Server.FileSystem.Locks.RemoveAll(login);
                        var also    = (keys   > 0 ? $", its {keys} SSH key(s)"      : "") +
                                      (totp       ? ", its one-time password secret" : "") +
                                      (passkeys > 0 ? $", its {passkeys} passkey(s)" : "") +
                                      (shares > 0 ? $", its {shares} shared link(s)" : "") +
                                      (locks  > 0 ? $", its {locks} WebDAV lock(s)"  : "");

                        cli.Server.Logger.Log(LogLevel.Info, $"{cli.Who} removed the login '{login}'{also}.");

                        return [ $"Removed '{login}'{also}, and signed it out everywhere. " +
                                 $"Its private directory stays on the disk: {Path.Combine(cli.Server.FileSystem.HomesDirectory ?? "", login)}" ];

                    }

                    default:
                        return [ $"Usage: {Help()}" ];

                }

            }
            catch (ArgumentException e)
            {
                return [ e.Message.Split(" (Parameter")[0] ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | add <login> [<password>] | passwd <login> [<password>] | groups <login> [<group>...] | " +
               $"keys <login> [add <public key> | remove <fingerprint>] | passkeys <login> [remove] | totp <login> [new | remove] | quota <login> [<size> | none] | remove <login>] - " +
                $"the logins; without a password one is made up and shown once, a password given has {Accounts.MinPasswordLength} characters at least; " +
                "'groups' with groups replaces the ones the login is in; " +
               $"'keys' are its SSH keys - the logins of @{Configuration.AdminGroup} get the command line over SSH with them; " +
                "'passkeys' are what it signs in with in the browser instead of the password; " +
                "'totp new' makes the secret of its time-based one-time passwords, for HTTPS and SSH, and shows it once; " +
                "'quota' is how much it may keep in its private directory: 500M, 10G, or none";

        #endregion

        #region (private static) Percent(Used, Limit)

        private static String Percent(Int64 Used, Int64 Limit)

            => Limit > 0
                   ? $"{Math.Round(100.0 * Used / Limit):0}%"
                   : "all of it";

        #endregion

        #region (private) Logins()

        private IEnumerable<String> Logins()

            => cli.Server.Accounts.All.Select(account => account.Login);

        #endregion

    }

}
