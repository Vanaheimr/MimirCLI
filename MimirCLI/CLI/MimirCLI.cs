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

using System.Reflection;
using System.Runtime.InteropServices;

using org.GraphDefined.Vanaheimr.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// The command line of a running file server: Styx's line editor - Tab,
    /// the history, a log that scrolls past above the line being typed - with
    /// the server's commands, from the first prompt until 'quit', Ctrl+C or a
    /// service manager's SIGTERM.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Commands are not listed anywhere: anything in this assembly that
    /// implements ICLICommand and can be built from a MimirCLI is one, found
    /// as Styx finds its own help, history and quit. A new command is a new
    /// file in CLI/CLICommands and nothing else.
    /// </para>
    /// <para>
    /// The base class is named with its namespace, because this one ends in
    /// CLI as well and a bare "CLI" here would be that namespace.
    /// </para>
    /// </remarks>
    public class MimirCLI : org.GraphDefined.Vanaheimr.CLI.CLI
    {

        #region Properties

        /// <summary>
        /// The server these commands are about.
        /// </summary>
        public MimirInstance  Server    { get; }

        /// <summary>
        /// The session over SSH this command line runs in; null on the console.
        /// </summary>
        public MimirSshSession?  Session    { get; }

        /// <summary>
        /// The login signed in over SSH; null on the console.
        /// </summary>
        public String?        Login
            => Session?.Login;

        /// <summary>
        /// Where the login signed in from; null on the console.
        /// </summary>
        public String?        From
            => Session?.From;

        /// <summary>
        /// The log of this session over SSH, with a level of its own; null on
        /// the console, which has the server's.
        /// </summary>
        public LogListener?   SessionLog    { get; set; }

        /// <summary>
        /// Who is typing here, as the log names it: "the console", or the login
        /// and where it signed in from.
        /// </summary>
        public String         Who
            => Login is null
                   ? "the console"
                   : $"'{Login}' over SSH from {From}";

        #endregion

        #region Constructor(s)

        /// <summary>
        /// The command line of the given server, on the console of this process.
        /// </summary>
        /// <param name="Server">The running server.</param>
        /// <param name="AssembliesWithCLICommands">Further assemblies to search for commands.</param>
        public MimirCLI(MimirInstance      Server,
                        params Assembly[]  AssembliesWithCLICommands)

            : base(AssembliesWithCLICommands)

        {

            this.Server = Server;

            RegisterCLIType(typeof(MimirCLI));

        }

        /// <summary>
        /// The command line of the given server on the given terminal, for a
        /// login signed in over SSH. 'quit' leaves the session; the server
        /// keeps running.
        /// </summary>
        /// <param name="Server">The running server.</param>
        /// <param name="Terminal">What the command line is typed at and written on.</param>
        /// <param name="Session">The session over SSH: who signed in, from where.</param>
        /// <param name="AssembliesWithCLICommands">Further assemblies to search for commands.</param>
        public MimirCLI(MimirInstance      Server,
                        ICLITerminal       Terminal,
                        MimirSshSession    Session,
                        params Assembly[]  AssembliesWithCLICommands)

            : base(Terminal, AssembliesWithCLICommands)

        {

            this.Server   = Server;
            this.Session  = Session;

            RegisterCLIType(typeof(MimirCLI));

        }

        #endregion


        #region (protected override) GetPrompt()

        /// <summary>
        /// Who types here at which server: the login signed in over SSH, or
        /// "mimir" on the console, which has none - and the server's hostname,
        /// because the consoles of a test server and the real one look alike
        /// otherwise.
        /// </summary>
        protected override String GetPrompt()

            => $"{Login ?? "mimir"}@{Server.Settings.Hostname}> ";

        #endregion


        #region RunUntilStopped()

        /// <summary>
        /// The console, until 'quit', Ctrl+C or SIGTERM: a prompt where somebody
        /// can type, and nothing but waiting where nobody can.
        /// </summary>
        /// <remarks>
        /// Started by systemd, from a script or with its output going into a
        /// file, there is no terminal to type at, and drawing a prompt throws
        /// rather than waits. Then the server simply runs, and the log is all
        /// there is on the console - but for the commands of an input that is
        /// a pipe or a file, which are run one by one (see RunCommandsFrom).
        /// </remarks>
        public async Task RunUntilStopped()
        {

            var canBeTypedAt = !Console.IsInputRedirected &&
                               !Console.IsOutputRedirected;

            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnCancelKeyPress(Object? Sender, ConsoleCancelEventArgs Event)
            {
                Event.Cancel = true;
                stopped.TrySetResult();
            }

            Console.CancelKeyPress += OnCancelKeyPress;

            PosixSignalRegistration? terminated = null;

            try
            {
                terminated = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => {
                                 context.Cancel = true;
                                 stopped.TrySetResult();
                             });
            }
            catch (PlatformNotSupportedException)
            {
                // Where there is no SIGTERM there is nothing that sends one.
            }

            var promptLeft = false;

            try
            {

                // Only now, when both are listened to: whoever waits for this line
                // may ask the server to stop the moment it is there.
                Console.WriteLine(canBeTypedAt
                                      ? "Type 'help' for what can be typed here, Tab to complete, 'quit' or Ctrl+C to stop."
                                      : Console.IsInputRedirected
                                            ? "Press Ctrl+C to stop. (No terminal here: the commands are read from the input, one per line, and 'quit' among them stops.)"
                                            : "Press Ctrl+C to stop. (No terminal here, so nothing to type at.)");
                Console.WriteLine();

                if (canBeTypedAt)
                    promptLeft = await Prompt(stopped.Task);

                else if (Console.IsInputRedirected)
                {
                    if (!await RunCommandsFrom(Console.In, Console.Out, stopped.Task))
                        await stopped.Task;
                }

                else
                    await stopped.Task;

            }
            finally
            {

                // The console back to the log alone, or the prompt would be put
                // back under every entry the shutdown writes.
                Server.Logger.ShareConsoleWith(null);

                if (promptLeft)
                    Console.WriteLine();

                Console.CancelKeyPress -= OnCancelKeyPress;
                terminated?.Dispose();

            }

        }

        #endregion

        #region RunCommandsFrom(Input, Output, Stopped)

        /// <summary>
        /// The commands of the given input, one per line, each answered on the
        /// output - until 'quit', the end of the input or the server is to stop.
        /// Says whether it was 'quit'.
        /// </summary>
        /// <remarks>
        /// A pipe or a file: 'echo "user add bob ..." | mimir', or a script of
        /// commands. Empty lines and lines starting with '#' are skipped. The
        /// end of the input does not stop the server: started by systemd the
        /// input is empty from the start, and the server is to run all the
        /// same. 'quit' among the commands stops it.
        /// </remarks>
        /// <param name="Input">The commands.</param>
        /// <param name="Output">Where their answers go.</param>
        /// <param name="Stopped">Done when the server is to stop.</param>
        public async Task<Boolean> RunCommandsFrom(TextReader  Input,
                                                   TextWriter  Output,
                                                   Task        Stopped)
        {

            using var stopping = new CancellationTokenSource();
            _ = Stopped.ContinueWith(_ => {
                    try { stopping.Cancel(); } catch (ObjectDisposedException) { }
                }, TaskScheduler.Default);

            while (!QuitCLI && !Stopped.IsCompleted)
            {

                // On a thread of its own: the console's reader blocks the one it
                // is called on, also when asked not to, for as long as whoever
                // holds the other end of a pipe says nothing.
                var reading = Task.Run(() => Input.ReadLineAsync(stopping.Token).AsTask());

                // Nor does it heed the token: it is left behind, waiting, on a
                // thread that keeps no process from ending.
                if (await Task.WhenAny(reading, Stopped) == Stopped)
                    return false;

                String? line;

                try
                {
                    line = await reading;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }

                if (line is null)
                    return false;

                line = line.Trim();

                if (line.Length == 0 || line.StartsWith('#'))
                    continue;

                var words = ParseCommandLine(line);

                if (words.Length == 0)
                    continue;

                var answer = await Execute(words, stopping.Token);

                // In one piece, so that the log does not land in its middle.
                if (answer.Length > 0)
                    await Output.WriteAsync(String.Join(Output.NewLine, answer) + Output.NewLine);

            }

            return QuitCLI;

        }

        #endregion

        #region (private) Prompt(Stopped)

        /// <summary>
        /// The prompt, until it is quit or the server is to stop - and a new one
        /// where one broke. Says whether a prompt is still standing.
        /// </summary>
        private async Task<Boolean> Prompt(Task Stopped)
        {

            var brokeAtOnce = false;

            while (true)
            {

                Server.Logger.ShareConsoleWith(WriteBlock);

                // On a thread of its own, because Console.ReadKey blocks the one
                // it is called on, and Ctrl+C would have nobody left to wake.
                var since   = System.Diagnostics.Stopwatch.GetTimestamp();
                var typing  = Task.Run(Run);

                await Task.WhenAny(Stopped, typing);

                // Quit - or stopped, and then the prompt is still reading keys.
                if (!typing.IsFaulted)
                    return !typing.IsCompleted;

                // A command line that broke is not somebody asking the server to
                // stop: a new one, unless the last one was already a new one and
                // broke again the moment it started.
                Server.Logger.ShareConsoleWith(null);

                var atOnce  = System.Diagnostics.Stopwatch.GetElapsedTime(since) < TimeSpan.FromSeconds(1);
                var giveUp  = atOnce && brokeAtOnce;

                brokeAtOnce = atOnce;

                Server.Logger.Log(
                    LogLevel.Warning,
                    $"The command line stopped working: {typing.Exception?.GetBaseException().Message} " +
                    (giveUp
                         ? "A new one broke again as soon as it started, so there is none; the server keeps running, and Ctrl+C stops it."
                         : "A new one is started.")
                );

                if (giveUp)
                {
                    await Stopped;
                    return false;
                }

            }

        }

        #endregion


        #region (static) Is(...) / CompleteCommand(...) / CompleteWord(...) / CompleteNext(...)

        // What every command of the server's needs for Tab, said once.

        /// <summary>
        /// Whether the first word is the given command, as typed in any case.
        /// </summary>
        public static Boolean Is(String Command, String Typed)

            => Command.Equals(Typed, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Tab on the first word: the command once it is whole, and before.
        /// </summary>
        public static IEnumerable<SuggestionResponse> CompleteCommand(String Command, String Typed)

            => Command.StartsWith(Typed, StringComparison.OrdinalIgnoreCase)
                   ? [ SuggestionResponse.CommandCompleted(Command) ]
                   : [];

        /// <summary>
        /// Tab on a word after the command: every candidate that begins with
        /// what was typed, completed where it is the only one that is whole.
        /// </summary>
        /// <param name="Before">The words before this one, the command among them.</param>
        /// <param name="Typed">What was typed of this one.</param>
        /// <param name="Candidates">What it could be.</param>
        public static IEnumerable<SuggestionResponse> CompleteWord(String               Before,
                                                                   String               Typed,
                                                                   IEnumerable<String>  Candidates)

            => Candidates.Where (candidate => candidate.StartsWith(Typed, StringComparison.OrdinalIgnoreCase)).
                          Select(candidate => candidate.Equals(Typed, StringComparison.OrdinalIgnoreCase)
                                                  ? SuggestionResponse.ParameterCompleted($"{Before} {candidate}")
                                                  : SuggestionResponse.ParameterPrefix   ($"{Before} {candidate}"));

        /// <summary>
        /// Tab right after a whole command: what can come next. The command line
        /// keeps no empty word at its end, so "user " arrives as "user", and a
        /// Tab that answered with the command it already was would never show
        /// the list it is there for.
        /// </summary>
        /// <param name="Command">The command.</param>
        /// <param name="Next">What can come after it.</param>
        public static IEnumerable<SuggestionResponse> CompleteNext(String               Command,
                                                                   IEnumerable<String>  Next)
        {

            var next = Next.Select(word => SuggestionResponse.ParameterPrefix($"{Command} {word}")).ToArray();

            return next.Length > 0
                       ? next
                       : [ SuggestionResponse.CommandCompleted(Command) ];

        }

        #endregion

    }

}
