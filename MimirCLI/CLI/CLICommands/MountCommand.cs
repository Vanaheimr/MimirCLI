/*
 * Copyright (c) 2010-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of Vanaheimr MimirCLI <https://www.github.com/Vanaheimr/MimirCLI>
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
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
    /// The mounts - the directories of the server that are shared - and who
    /// may do what with each: list them, add one, take one away, grant a
    /// login, a group or everybody reading or writing.
    /// </summary>
    /// <remarks>
    /// A change counts at once, also for sessions that are open: every request
    /// looks up the mounts anew.
    /// </remarks>
    /// <param name="CLI">The command line.</param>
    public class MountCommand(MimirCLI CLI) : ACLICommand<MimirCLI>(CLI),
                                              ICLICommand
    {

        #region Data

        /// <summary>
        /// The name this is typed as.
        /// </summary>
        public const String CommandName = "mount";

        private static readonly String[] subcommands  = [ "list", "add", "remove", "grant" ];
        private static readonly String[] accesses     = [ "r", "rw", "none" ];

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

            var what        = Arguments[1].ToLowerInvariant();
            var needsMount  = what is "remove" or "grant";

            if (Arguments.Length == 2)
                return needsMount
                           ? MimirCLI.CompleteNext($"{CommandName} {what}", Paths())
                           : MimirCLI.CompleteWord(CommandName, Arguments[1], subcommands);

            if (Arguments.Length == 3 && needsMount)
                return MimirCLI.CompleteWord($"{CommandName} {what}", Arguments[2], Paths());

            if (what == "grant")
            {

                var principals = Principals();

                if (Arguments.Length == 3)
                    return MimirCLI.CompleteNext($"{CommandName} grant {Arguments[2]}", principals);

                if (Arguments.Length == 4)
                    return MimirCLI.CompleteWord($"{CommandName} grant {Arguments[2]}", Arguments[3], principals);

                if (Arguments.Length == 5)
                    return MimirCLI.CompleteWord($"{CommandName} grant {Arguments[2]} {Arguments[3]}", Arguments[4], accesses);

            }

            return [];

        }

        #endregion

        #region Execute(Arguments, CancellationToken)

        public override Task<String[]> Execute(String[]           Arguments,
                                               CancellationToken  CancellationToken)

            => Task.FromResult(Run(Arguments));

        private String[] Run(String[] Arguments)
        {

            var server  = cli.Server;
            var mounts  = server.Mounts;
            var what    = Arguments.Length > 1 ? Arguments[1].ToLowerInvariant() : "list";

            try
            {

                switch (what)
                {

                    case "list" when Arguments.Length <= 2:

                        if (mounts.All.Count == 0)
                            return [ $"No mounts in {mounts.FilePath}: every login sees its private directory only. " +
                                      "'mount add <path> <directory>' shares a directory." ];

                        return [
                            $"{mounts.All.Count} mount(s) in {mounts.FilePath}:",
                            .. mounts.All.Select(mount => $"  {Banner.Describe(server, mount)}")
                        ];

                    case "add" when Arguments.Length == 4:
                    {

                        var path       = VirtualPath.Parse(Arguments[2]);
                        var directory  = Arguments[3];
                        var resolved   = server.FileSystem.ResolveDirectory(directory);

                        mounts.Add(path, directory, resolved);

                        server.Logger.Log(LogLevel.Info, $"{cli.Who} mounted {resolved} at {path}.");

                        return [
                            $"{resolved} is mounted at {path} - for nobody yet.",
                            $"'mount grant {path} <login | @group | *> r|rw' lets somebody see it."
                        ];

                    }

                    case "remove" when Arguments.Length == 3:
                    {

                        var path = VirtualPath.Parse(Arguments[2]);

                        if (!mounts.Remove(path))
                            return [ $"There is no mount at '{path}'." ];

                        server.Logger.Log(LogLevel.Info, $"{cli.Who} removed the mount at {path}.");

                        return [ $"Removed the mount at {path}. Its directory and the files in it stay on the disk." ];

                    }

                    case "grant" when Arguments.Length == 5:
                    {

                        var path       = VirtualPath.Parse(Arguments[2]);
                        var principal  = Arguments[3];

                        if (!MountTable.TryParseAccess(Arguments[4], out var access))
                            return [ $"'{Arguments[4]}' is no access: r to read, rw to read and write, none for nothing." ];

                        var mount = mounts.Grant(path, principal, access);

                        server.Logger.Log(LogLevel.Info, $"{cli.Who} granted {principal} '{MountTable.AccessName(access)}' on {path}.");

                        if (principal != "*" && !principal.StartsWith('@') && server.Accounts.Find(principal) is null)
                            return [ $"{Banner.Describe(server, mount)}",
                                     $"There is no login '{principal}' (yet): the grant counts once there is." ];

                        return [ Banner.Describe(server, mount) ];

                    }

                    default:
                        return [ $"Usage: {Help()}" ];

                }

            }
            catch (Exception e) when (e is ArgumentException or VirtualFileSystemException)
            {
                return [ e.Message.Split(" (Parameter")[0] ];
            }

        }

        #endregion

        #region Help()

        public override String Help()

            => $"{CommandName} [list | add <path> <directory> | remove <path> | grant <path> <login | @group | *> r|rw|none] - " +
                "the directories of the server shared at a path, and who may read or write them; " +
                "a relative directory is below the data directory";

        #endregion

        #region (private) Paths() / Principals()

        private IEnumerable<String> Paths()

            => cli.Server.Mounts.All.Select(mount => mount.Path.ToString());

        private IEnumerable<String> Principals()

            => [ "*",
                 .. cli.Server.Accounts.All.SelectMany(account => account.Groups).Distinct().Order().Select(group => $"@{group}"),
                 .. cli.Server.Accounts.All.Select(account => account.Login) ];

        #endregion

    }

}
