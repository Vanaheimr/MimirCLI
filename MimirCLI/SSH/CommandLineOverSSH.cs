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
using org.GraphDefined.Vanaheimr.Hermod.SSH;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// The server's command line over SSH: what a login of @admins signed in
    /// with ssh or PuTTY gets, and nothing else - no shell of the machine, no
    /// command of its choosing, no tunnels.
    /// </summary>
    /// <remarks>
    /// The SSH server is Mimir's (<see cref="MimirSshServer"/>): it decides who
    /// gets in, and ends a session whose login loses what let it in. What is
    /// here is the terminal, the command line on it and the log beside it.
    /// </remarks>
    public static class CommandLineOverSSH
    {

        #region Serve(Server, Session, Context, CancellationToken)

        /// <summary>
        /// The command line on the terminal of the given session, until the
        /// login leaves - 'quit', 'exit', Ctrl+D - closes the window, the server
        /// stops, or the session is ended. The server keeps running in every
        /// case but the third.
        /// </summary>
        public static async ValueTask<Int32> Serve(MimirInstance      Server,
                                                   MimirSshSession    Session,
                                                   SshShellContext    Context,
                                                   CancellationToken  CancellationToken)
        {

            if (Context.Size is not SshWindowSize size)
            {
                await Context.WriteAsync("This is the command line of a file server, and it wants a terminal to be typed at: " +
                                         "connect with ssh -t, or with PuTTY.\r\n",
                                         CancellationToken);
                return 1;
            }

            await using var terminal = new VT100Terminal((bytes, ct) => Context.WriteAsync(bytes, ct), Width: Columns(size));

            Context.WindowChanged += changed => terminal.Width = Columns(changed);
            Context.Signalled     += signal  => { if (signal is "INT" or "TERM") terminal.Interrupt(); };

            using var cli = new MimirCLI(Server, terminal, Session);

            // The log, from where the console shows it, written around the line being typed.
            cli.SessionLog = Server.Logger.Listen(Server.Logger.MinimumLevel ?? LogLevel.Info,
                                                  (level, line, color) => cli.WriteBlock(t => t.WriteLine(line, color)));

            var reading = terminal.ReadFromAsync(Context.Input, CancellationToken);

            try
            {

                terminal.WriteLine($"File server {Server.Settings.Hostname}: signed in as '{Session.Login}' from {Session.From}.");
                terminal.WriteLine("Type 'help' for what can be typed here, Tab to complete; 'quit' or Ctrl+D leaves, and the server keeps running.");
                terminal.WriteLine();

                await cli.Run(CancellationToken);

                if (!Context.Closed.IsCancellationRequested)
                {

                    if (Session.EndedBecause is String because)
                    {
                        terminal.WriteLine();
                        terminal.WriteLine($"This session was ended: {because}.");
                    }

                    else if (Context.Stopping.IsCancellationRequested)
                    {
                        terminal.WriteLine();
                        terminal.WriteLine("The file server is shutting down.");
                    }

                    await terminal.FlushAsync().WaitAsync(TimeSpan.FromSeconds(2));

                }

            }
            catch (Exception) when (Context.Closed.IsCancellationRequested || CancellationToken.IsCancellationRequested)
            {
                // The window was closed in the middle of something, or the session ended.
            }
            catch (IOException)
            {
                // The far end stopped taking what it was sent.
            }
            catch (TimeoutException)
            {
                // The goodbye did not get through in time; the session ends regardless.
            }
            finally
            {

                cli.SessionLog.Dispose();

                Server.Logger.Log(LogLevel.Info,
                                  $"'{Session.Login}' left the command line over SSH after {StatusCommand.Describe(DateTimeOffset.UtcNow - Session.Since)}" +
                                  (Session.EndedBecause is String because
                                       ? $": the session was ended - {because}."
                                       : Context.Stopping.IsCancellationRequested
                                             ? ", as the server stopped."
                                             : "."));

            }

            _ = reading.ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);

            return Session.EndedBecause is null ? 0 : 1;

        }

        #endregion

        #region (private static) Columns(Size)

        /// <summary>
        /// How wide the terminal is: what the client said, and 80 where it said
        /// 0 - which OpenSSH does when its own output is not a terminal.
        /// </summary>
        private static Int32 Columns(SshWindowSize Size)

            => Size.Columns == 0
                   ? 80
                   : (Int32) Math.Min(Size.Columns, 1000);

        #endregion

    }

}
