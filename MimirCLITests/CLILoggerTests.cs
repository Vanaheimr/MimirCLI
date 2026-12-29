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

using org.GraphDefined.Vanaheimr.Mimir.CLI;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI.Tests
{

    /// <summary>
    /// The log on the console, and on the command lines over SSH.
    /// </summary>
    [TestFixture]
    public class CLILoggerTests
    {

        /// <summary>
        /// Whatever a client got into an entry: what is written is one line,
        /// and nothing a terminal would act on.
        /// </summary>
        [Test]
        public void AnEntry_IsOneLine_WithoutControlCharacters()
        {

            var logger  = new CLILogger(null);
            var lines   = new List<String>();

            using (logger.Listen(LogLevel.Info, (_, line, _) => lines.Add(line)))
                logger.Log(LogLevel.Info, "one\r\ntwo\nthree\u001b]0;title\u0007\u009b2J\tfour \u00e4\u20ac");

            Assert.That(lines,         Has.Count.EqualTo(1));
            Assert.That(lines[0][13..], Is.EqualTo("[INF] one two three ]0;title  2J four \u00e4\u20ac"));

        }

    }

}
