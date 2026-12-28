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

using org.GraphDefined.Vanaheimr.Hermod;
using org.GraphDefined.Vanaheimr.Hermod.ACME;

#endregion

namespace org.GraphDefined.Vanaheimr.Mimir.CLI
{

    /// <summary>
    /// The certificate of the hostname from an ACME certificate authority -
    /// Let's Encrypt, unless told otherwise - proven by tls-alpn-01 on the
    /// server's own HTTPS port, and renewed while the server runs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The account key, and the certificate with its key, are kept in
    /// config/acme: account.pem, fullchain.pem and privkey.pem, as certbot
    /// names them. A start that finds a certificate there that is not due asks
    /// the certificate authority for nothing.
    /// </para>
    /// <para>
    /// Until there is one, the server shows the self-signed certificate of the
    /// first start: the certificate authority's handshake that proves the name
    /// needs a server that speaks TLS already. A certificate authority that
    /// cannot be reached stops nothing: the server runs, and it is asked again
    /// an hour later.
    /// </para>
    /// </remarks>
    public sealed class AcmeCertificates : IAsyncDisposable
    {

        #region Data

        private readonly ServerSettings           settings;
        private readonly CLILogger                logger;
        private readonly ACMEAccountKey           accountKey;
        private readonly ACMEClient               client;
        private readonly ACMECertificateManager   manager;
        private readonly CancellationTokenSource  stopping  = new();
        private          Task?                    running;
        private volatile String?                  accountError;

        #endregion

        #region Properties

        /// <summary>
        /// What answers the certificate authority's tls-alpn-01 handshakes on
        /// the server's port.
        /// </summary>
        public TLSALPN01ChallengeResponder  Responder        { get; }

        /// <summary>
        /// The certificate authority, as a person knows it.
        /// </summary>
        public String                       Authority        { get; }

        /// <summary>
        /// How long to wait after a certificate authority that could not be
        /// reached, before the account is asked for again.
        /// </summary>
        public TimeSpan                     RetryInterval    { get; }

        /// <summary>
        /// The certificate from the certificate authority; null while there is
        /// none yet.
        /// </summary>
        public ACMECertificate?             Certificate
            => manager.Certificate;

        /// <summary>
        /// The certificate with its intermediates, as the server shows it; null
        /// while there is none yet.
        /// </summary>
        public ServerCertificateChain?      Current
            => manager.Current;

        /// <summary>
        /// Why the last attempt failed; null where it did not.
        /// </summary>
        public String?                      LastError
            => accountError ?? manager.LastError;

        #endregion

        #region Constructor(s)

        /// <summary>
        /// The certificate the settings ask for, as it is kept - nothing asked
        /// of the certificate authority before <see cref="Start"/>.
        /// </summary>
        /// <param name="Settings">The hostname, the contact and the certificate authority.</param>
        /// <param name="Logger">Where it says what it got, and what failed.</param>
        /// <param name="PollInterval">How often an order is looked at; every two seconds by default.</param>
        /// <param name="RetryInterval">How long to wait after a failure; an hour by default.</param>
        public AcmeCertificates(ServerSettings  Settings,
                                CLILogger       Logger,
                                TimeSpan?       PollInterval    = null,
                                TimeSpan?       RetryInterval   = null)
        {

            this.settings       = Settings;
            this.logger         = Logger;
            this.RetryInterval  = RetryInterval ?? TimeSpan.FromHours(1);
            this.Authority      = AuthorityOf(Settings.AcmeDirectoryURL);
            this.Responder      = TLSALPN01ChallengeResponder.WithoutListener();

            PrivateFiles.CreateDirectory(Settings.AcmeDirectory);

            accountKey  = ACMEAccountKey.LoadOrCreate(AccountKeyPath);
            client      = new ACMEClient(Settings.AcmeDirectoryURL,
                                         accountKey,
                                         PollInterval: PollInterval);

            // A certificate authority that refused the key's algorithm, and
            // the account was opened with another: that one is the account now.
            client.OnAccountKeyChanged += key => PrivateFiles.Write(AccountKeyPath, System.Text.Encoding.UTF8.GetBytes(key.ToPem()));

            manager     = new ACMECertificateManager(client,
                                                     [ Settings.Hostname ],
                                                     [ Responder ],
                                                     Directory:      Settings.AcmeDirectory,
                                                     RetryInterval:  this.RetryInterval);

            manager.OnRenewed        += certificate => logger.Log(LogLevel.Info,
                                                                  $"The TLS certificate for {Settings.Hostname} from {Authority} is in place, valid until {certificate.NotAfter:yyyy-MM-dd}.");

            manager.OnRenewalFailed  += why         => logger.Log(LogLevel.Warning,
                                                                  $"No TLS certificate for {Settings.Hostname} from {Authority}: {why} " +
                                                                  (manager.Current is not null
                                                                       ? "The one before is shown"
                                                                       : "The self-signed one is shown meanwhile") +
                                                                  $"; it is asked again in {Describe(this.RetryInterval)}.");

        }

        #endregion


        #region Start()

        /// <summary>
        /// Open the account and fetch the certificate where it is due, then go
        /// on renewing it - all in the background, once the server listens.
        /// </summary>
        public void Start()
        {
            running ??= Task.Run(() => RunAsync(stopping.Token));
        }

        #endregion

        #region (private) RunAsync(CancellationToken)

        private async Task RunAsync(CancellationToken CancellationToken)
        {

            // The account first: a new key opens one, a known key finds its
            // own. Agreeing to the terms of service is what --acme says.
            while (!CancellationToken.IsCancellationRequested)
            {
                try
                {

                    await client.CreateAccountAsync([ settings.AcmeContact! ],
                                                    TermsOfServiceAgreed:  true,
                                                    CancellationToken:     CancellationToken);

                    accountError = null;
                    break;

                }
                catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {

                    accountError = $"the account at {Authority} could not be opened: {e.Message}";

                    logger.Log(LogLevel.Warning,
                               $"No TLS certificate for {settings.Hostname} from {Authority}: {accountError} " +
                               (manager.Current is not null
                                    ? "The one before is shown"
                                    : "The self-signed one is shown meanwhile") +
                               $"; it is asked again in {Describe(RetryInterval)}.");

                    try
                    {
                        await Task.Delay(RetryInterval, CancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                }
            }

            try
            {
                await manager.StartAsync(CancellationToken);
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            { }

        }

        #endregion


        #region (static) AuthorityOf(DirectoryURL)

        /// <summary>
        /// The certificate authority of a directory, as a person knows it.
        /// </summary>
        public static String AuthorityOf(Uri DirectoryURL)

            => DirectoryURL == ACMEClient.LetsEncrypt         ? "Let's Encrypt"
             : DirectoryURL == ACMEClient.LetsEncryptStaging  ? "Let's Encrypt staging"
             : DirectoryURL.Authority;

        #endregion

        #region (private) AccountKeyPath / Describe(Time)

        private String AccountKeyPath
            => Path.Combine(settings.AcmeDirectory, "account.pem");

        private static String Describe(TimeSpan Time)

            => Time >= TimeSpan.FromHours(1)   ? $"{Time.TotalHours:0.#} hour(s)"
             : Time >= TimeSpan.FromMinutes(1) ? $"{Time.TotalMinutes:0.#} minute(s)"
             :                                   $"{Time.TotalSeconds:0.#} second(s)";

        #endregion

        #region DisposeAsync()

        public async ValueTask DisposeAsync()
        {

            stopping.Cancel();

            if (running is not null)
            {
                try
                {
                    await running;
                }
                catch (Exception)
                {
                    // Said in the log already.
                }
            }

            await manager.  DisposeAsync();
            await Responder.DisposeAsync();

            client.    Dispose();
            accountKey.Dispose();
            stopping.  Dispose();

        }

        #endregion

    }

}
