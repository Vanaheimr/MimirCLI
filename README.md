# MimirCLI

[![CI](https://github.com/Vanaheimr/MimirCLI/actions/workflows/ci.yml/badge.svg)](https://github.com/Vanaheimr/MimirCLI/actions/workflows/ci.yml)
[![Nightly](https://github.com/Vanaheimr/MimirCLI/actions/workflows/nightly.yml/badge.svg)](https://github.com/Vanaheimr/MimirCLI/actions/workflows/nightly.yml)

A file server in the spirit of Dropbox and ownCloud, run from a console: every
login has a private directory, the server shares further directories — on any
disk — with the logins, groups or everybody it is told to, and a browser shows
what is there.

What the server *is* lives in the library [Mimir](libs/Mimir/README.md); this
repository is the thin program around it, in the style of the other Vanaheimr
CLIs: defaults in code ([`Configuration.cs`](MimirCLI/Configuration.cs)),
switches for one start, a banner that says what matters, and a command line
with Tab completion while the server runs.

> **Status: in use, phases 1 to 14.6 of the work plan.** The server keeps logins, mounts
> and the virtual file system, speaks its HTTP API over HTTPS — see [the
> API](libs/Mimir/README.md#the-http-api) — and has a file browser for it:
> signing in with a password or a passkey, files and whole folders by drag and
> drop, uploads that go on after a broken connection, previews, a trash and old
> versions, links and letter boxes for people without a login, and the
> administration of the server. The same files
> are a network drive over WebDAV, and every login with a key gets them over
> SFTP. Its command line is served over SSH as well, and it runs as a systemd
> service. Two or more servers keep each other alike (`peer`), and the
> library of the sync clients, [MimirSyncClient](libs/Mimir/README.md#the-sync-clients),
> keeps a folder alike with them, going to another server when its own is
> down. The program around it, [MimirSyncClientCLI](https://github.com/Vanaheimr/MimirSyncClientCLI),
> keeps folders of a computer alike with the servers on Windows, macOS and
> Linux, in the background from sign-in on. For a server on the Internet,
> see [On the Internet](#on-the-internet).

## Run it

```powershell
git clone --recurse-submodules https://github.com/Vanaheimr/MimirCLI.git
```

```powershell
dotnet run --project MimirCLI\MimirCLI
```

The first build runs `npm install` and webpack for the frontend in
`libs/Mimir/Frontend`, so Node.js 22.18 or newer has to be on the PATH. The first
start makes what it does not find — and says so in its banner:

- the login `admin` (group `admins`) with a password shown **once**,
- the mount `/shared` → `MimirCLI/data/shared`, for every login to read and write,
- a self-signed TLS certificate for `localhost`,
- an SSH host key for the command line over SSH.

Then <https://localhost:8443/> answers (the browser will warn about the
self-signed certificate) — on this machine only, as the SSH port does:
`--web-listen any` lets other machines in. Everything it writes is in
`MimirCLI/config/` and `MimirCLI/data/` — see
[`config/README.md`](MimirCLI/config/README.md).

```powershell
dotnet run --project MimirCLI\MimirCLI -- --help
```

lists the switches (all commands here are run from the folder the clone was
made in): hostname, web port and its listen address, certificate or `--acme`,
SSH, the configuration and data directories, `--frontend <dir>` to serve the
frontend from `npm run watch` instead of the built-in one, the console log
level, and `--systemd-unit`. `--web-port 0` and `--ssh-port 0` let the system pick the
ports; the banner names the ones it picked.

Sign in there with `admin` and the password the first start showed (`<pw>`
below). From a
script, curl speaks the same API — `curl.exe`, because in Windows PowerShell
5.1 `curl` is `Invoke-WebRequest`; `-k` accepts the self-signed certificate:

```powershell
curl.exe -k -u admin:<pw> -T notes.txt https://localhost:8443/api/v1/files/shared/notes.txt
```

```powershell
curl.exe -k -u admin:<pw> https://localhost:8443/api/v1/list/shared
```

```powershell
curl.exe -k -u admin:<pw> -o notes.txt https://localhost:8443/api/v1/files/shared/notes.txt
```

## Trash and old versions

What is removed or replaced through the server — in the browser, over WebDAV
or SFTP, by a sync client or another server — is kept for 30 days:
**Trash** at the top of the browser brings it back, and the clock beside a
file shows its old versions. At the prompt, `trash alice` lists alice's and
`trash alice restore <id>` brings something back. `--keep-versions <days>`
keeps it longer or shorter, `--keep-versions 0` not at all. What is changed
on the disk behind the server's back is not kept, and none of this is a
backup: it is on the same disk. See [the
rules](libs/Mimir/README.md#trash-and-old-versions).

## Your own login

The name at the top right leads to it. Everybody changes their own password
there, and adds **passkeys**: signing in with a finger, a face or a PIN.
Passkeys need the server at a host name — not an address — with a certificate
the browser trusts: `--acme`, or a real one with `--certificate`; on the
machine itself `localhost` will do. A passkey works at the one host name it
was made at. For servers that replicate as `files-a.example.org` and
`files-b.example.org`, start each with `--passkey-domain example.org`, before
the first passkey is made: then one works at all of them.

## Administration in the browser

The logins of `@admins` find **Administration** at the top: logins with their
groups, quotas and passwords, shared folders and who may do what with them,
and the other servers. A change asks for the password once more when it was
given more than 15 minutes ago. Only folders below the data directory are
shared from there; any other one is `mount add` at the prompt. The last login
of `@admins` can neither be removed nor leave the group. `--no-web-admin`
leaves all of it out: then there is the command line alone.

## Links for people without a login

The share button beside a file or folder makes a link that anybody who has it
opens without a login — to look and download, never to change — for 7 days,
1, 30 or until taken back, with a password if you like. The link is shown
once; **Shared links** at the top lists yours and takes them back. At the
prompt, `share add alice /shared/plan.pdf` makes one for alice. A link only
ever gives away what its login may still change: see
[the rules](libs/Mimir/README.md#links-for-people-without-a-login).

A folder can be a **letter box** instead: whoever has the link puts files in,
and sees nothing of what is there — not even whether a name is taken. It
takes 10 GiB at most unless told otherwise. At the prompt: `share drop alice
/shared/inbox 7 500M`. When servers replicate, update all of them before the
first letter box or passkey is made: an older one does not know them, and
does not hand them on.

## As a network drive

The files are a network drive over WebDAV at `https://<host>:8443/dav/`
(from another machine with `--web-listen any`),
signed in with a login and its password; the file browser shows the address
of every folder below its list. See [the rules](libs/Mimir/README.md#webdav).

- **Windows:** Explorer, *This PC* → *Map network drive* → *Connect to a
  Web site…*, or `net use`. Windows sends a password over HTTPS only, and
  only to a server whose certificate it trusts — the self-signed one of the
  first start it does not: get one from Let's Encrypt with `--acme`, give
  `--certificate` a real one, or trust that one on the client. It also refuses files over 50 MB until
  `FileSizeLimitInBytes` in
  `HKLM\SYSTEM\CurrentControlSet\Services\WebClient\Parameters` says more.
- **macOS:** Finder, *Go* → *Connect to Server…*,
  `https://<host>:8443/dav/`.
- **Linux:** GNOME Files and KDE Dolphin take `davs://<host>:8443/dav/`;
  davfs2 and rclone mount it.

```powershell
net use M: https://files.example.org:8443/dav/ /user:alice
```

A program that has a file open keeps it locked — for others, and for the
file browser. A lock it leaves behind ends by itself within an hour;
`locks remove` at the prompt ends it at once.

## Over SFTP

Every login with a key gets its files over SFTP, on the SSH port — the same
files, rights and locks as in the browser and over WebDAV. The administrator
gives it the key, at the prompt or over SSH:

```powershell
user keys bob add ssh-ed25519 AAAA... bob@laptop
```

```powershell
sftp -P 8022 bob@127.0.0.1
```

WinSCP, FileZilla, rclone and sshfs take the same. A client begins in `/home`,
the login's private directory; `/` shows the mounts it may see. A file being
uploaded becomes the file when it is complete; an upload that breaks off
leaves the old one as it was. `--ssh-listen any` lets other machines in —
passwords are not taken over SSH, only keys. See [the
rules](libs/Mimir/README.md#sftp).

## Synced folders

[MimirSyncClientCLI](https://github.com/Vanaheimr/MimirSyncClientCLI) keeps a
folder of a computer alike with the login's `/home`, or with any path it may
write. It is set up at its own prompt, once:

```text
mimir-sync> server add https://localhost:8443/ <sha-256>
mimir-sync> account bob
mimir-sync> folder add D:\Mimir
mimir-sync> autostart on
```

The SHA-256 is the one this server's banner shows for its self-signed
certificate; the client shows the one it was given, to compare. One server is
enough: the client learns the others it replicates
with (`peer`) and goes on with them when this one is down.

What was removed is remembered for a year, so that a computer or another
server that still has it does not bring it back; a client that was away for
longer keeps those files. `--keep-removals <days>` makes that longer or
shorter, 30 days at least, and `--keep-removals forever` forgets nothing. See
[the rules](libs/Mimir/README.md#replication).

The client can also keep no password at all:
- `account bob --key <private key file>` signs in with one of bob's SSH keys
  (`user keys bob add ...`).
- `account bob --totp` signs in with time-based one-time passwords of a
  secret that `user totp bob new` makes here and shows once. The same secret
  also signs in over SSH, as keyboard-interactive.

With a key or one-time passwords, the client can sync over the SSH port as
well — the sync subsystem, CBOR in a channel of the SSH connection — taking
this server by the fingerprint of its host key, the one the banner shows:

```text
mimir-sync> server add ssh://localhost:8022 SHA256:...
```

`--ssh-listen any` lets other machines do so. See [the
protocol](libs/Mimir/README.md#sync-over-ssh).

## The command line over SSH

The same command line is served over SSH, on the loopback, port 8022 — the way
to it for a server without a console, such as one systemd runs. It is for the
logins of `@admins`, and only with a key: give the first login yours at the
start, or at the prompt with `user keys admin add <public key>`:

```powershell
dotnet run --project MimirCLI\MimirCLI -- --authorize-ssh-key admin=C:\Users\me\.ssh\id_ed25519.pub
```

```powershell
ssh -p 8022 admin@127.0.0.1
```

ssh shows the host key's fingerprint the first time; the banner shows the same.
`quit` or Ctrl+D leaves, and the server keeps running. Each session has a log
of its own (`log` there changes it alone), `who` lists who is signed in. A
login taken out of `@admins`, removed, or whose key is taken loses its session
at once. `--ssh-listen any` serves it on every address, `--no-ssh` neither it
nor SFTP.

## A certificate from Let's Encrypt

```powershell
dotnet run --project MimirCLI\MimirCLI -- --hostname files.example.org --web-listen any --web-port 443 --acme admin@example.org
```

gets the certificate for the hostname from Let's Encrypt and renews it while
the server runs; the address is the account's contact, and `--acme` agrees to
Let's Encrypt's terms of service. The name is proven on port 443 of the
hostname, on the server's own web port (tls-alpn-01): `--web-port 443`, or a
port-forward from 443 to the port it listens on. No port 80 is needed. The
web port has to be reachable from outside, so `--acme` takes `--web-listen
any` (or the one public address): with the port on localhost only, the server
does not start, and says why.

- Until the certificate is there, the self-signed one of the first start is
  shown, and a certificate authority that cannot be reached stops nothing: it
  is asked again an hour later. The banner and `status` say how far it is.
- The account key and the certificate are kept in `config/acme/`
  (`account.pem`, `fullchain.pem`, `privkey.pem`). A restart asks Let's Encrypt
  for nothing until the certificate is due.
- `--acme-staging` tries it out against Let's Encrypt's staging, whose
  certificates nobody trusts and whose rate limits are far higher;
  `--acme-directory <url>` takes another ACME certificate authority.
- Sync clients and peers that pinned the self-signed certificate go on
  without anything to do: a certificate the system trusts is taken as well as
  the pinned one.

## As a systemd service

```powershell
dotnet run --project MimirCLI\MimirCLI -- --hostname files.example.org --systemd-unit
```

writes a service unit for these switches — `Type=notify`, a user of its own,
its folders in `/var/lib/mimir` — and starts nothing. The first start's
password goes into `/var/lib/mimir/first-start.txt` rather than into the
journal. See [docs/systemd.md](docs/systemd.md).

## On the Internet

**Ports.** Open the web port and, only if it is wanted, the SSH port.
Nothing else is needed, and no port 80. Both listen on localhost only until a
switch says otherwise.

| Port | What comes over it | Open it when |
|------|--------------------|--------------|
| 443 with `--web-port 443 --acme`, else 8443 | the browser, the HTTP API, WebDAV, links, sync clients, peers; the proof for Let's Encrypt | always: `--web-listen any` |
| 8022 | SFTP, sync over SSH, the command line for `@admins` | SFTP or sync over SSH is wanted: `--ssh-listen any`, as it listens on the loopback only otherwise |

Over SSH a login signs in with a key or a one-time password, never with its
password; the command line takes `@admins` with a key only. `--no-ssh` closes
the port altogether.

**What the server does by itself.**

- **Wrong secrets.** Wrong passwords, one-time passwords, signatures of a
  sign-in with a key and peer secrets are counted per address, over HTTP and
  SSH together; an IPv6 address counts with its /64. 5 cost nothing; after
  them the address waits 1 second for its next attempt, then 2, 4 and so on,
  up to 15 minutes, answered 429 over HTTP and turned away over SSH.
- **Connections.** An address holds 100 connections at most.
- **Slow clients.** A request header, the JSON of a sign-in and a body nobody
  reads get 30 seconds; only an upload of somebody signed in may take hours.
- **Passwords.** A new one has 12 characters at least.
- **The certificate.** `--acme` gets it from Let's Encrypt and renews it; see
  [above](#a-certificate-from-lets-encrypt).

**fail2ban.** It can turn the same wrong secrets away at the firewall. Every
one the server counts is a warning that names the address it came from:

```text
12:00:01.234 [WRN] Sign-in as 'alice' from 192.0.2.7 failed: wrong login or password.
12:00:01.567 [WRN] Sign-in over SSH as 'alice' from 198.51.100.4 failed: wrong one-time password.
```

The same comes from `HTTP Basic as` (WebDAV), `A one-time password as`,
`Sign-in with an SSH key as`, `Sign-in with a passkey as`, `Wrong password for
the share`, `Wrong password of` - where somebody signed in is asked for it once
more - and `Replication: a request from ... without the secret of a peer`. A
key that an SSH client merely tries is no warning: a client tries every key it
has.
For the systemd service of [docs/systemd.md](docs/systemd.md), whose log is in
the journal, `/etc/fail2ban/filter.d/mimir.conf`:

```ini
[Definition]
failregex = ^\S+ \[WRN\] (?:Sign-in(?: over SSH| with an SSH key| with a passkey)?|HTTP Basic|A one-time password) as '.*' from <ADDR> failed: [^']*$
            ^\S+ \[WRN\] Wrong password for the share \S+ from <ADDR>\.$
            ^\S+ \[WRN\] Wrong password of '.*', signed in from <ADDR>, where it was asked for once more\.$
            ^\S+ \[WRN\] Replication: a request from <ADDR> without the secret of a peer\.$
journalmatch = _SYSTEMD_UNIT=mimir.service
```

and `/etc/fail2ban/jail.d/mimir.conf`, with the ports it listens on:

```ini
[mimir]
enabled  = true
backend  = systemd
port     = 443,8022
maxretry = 10
findtime = 10m
bantime  = 1h
```

The login comes before the address and the line ends with the server's own
words, so that a login made up to look like an address bans nobody else.
With 10 in 10 minutes, somebody who goes on guessing after the server's 5
free attempts is banned within a minute, and somebody who mistypes a few
times is not. fail2ban bans the one address, the server counts the whole /64.
`sudo fail2ban-regex systemd-journal mimir` shows what the filter finds in
the journal.

**Updates.** Mimir, Hermod (HTTP, TLS, SSH) and Styx come from this repository
and its submodules: `git pull --recurse-submodules`, build, and replace the
program as in [Updating](docs/systemd.md#updating); what the server keeps
stays. The .NET runtime, and the OpenSSL it uses for TLS on Linux, come with
the distribution's updates: the server takes a new one at its next restart,
`sudo systemctl restart mimir`.

**Passkeys.** `user passkeys <login>` lists a login's and takes them away, for
when a device is lost.

## At the prompt

| Command | What it does |
|---------|--------------|
| `status` | since when it runs, where it answers, its logins, mounts, sessions, shared links and locks |
| `config` | the banner once more |
| `user list` / `add <login> [<pw>]` / `passwd <login> [<pw>]` / `groups <login> [<group>…]` / `remove <login>` | the logins; without a password one is made up (20 characters) and shown once, a password given has 12 characters at least; `remove` takes their SSH keys, links and locks along |
| `user keys <login>` / `keys <login> add <public key>` / `keys <login> remove <fingerprint>` | a login's SSH keys — for SFTP, and for the command line where it is in `@admins` |
| `user passkeys <login> [remove]` | what a login signs in with in the browser instead of the password, and taking all of them away |
| `user quota <login> [<size>\|none]` | how much a login may keep in its private directory — `500M`, `10G`, `1.5T` — and how much it keeps |
| `mount list` / `add <path> <dir>` / `remove <path>` / `grant <path> <login\|@group\|*> r\|rw\|none` | the shared directories and who may read or write them |
| `ls <login> [<path>]` | what a login sees in the virtual file system |
| `locks` / `locks remove <id>` | the WebDAV locks — what is held open, by whom, for how long — and ending one that is in the way |
| `share list` / `add <login> <path> [<days>\|never] [<pw>]` / `remove <id>` | the links for people without a login; `add` makes one of the login's, for 7 days unless told otherwise, and shows it once |
| `share drop <login> <folder> [<days>\|never] [<size>\|unlimited] [<pw>]` | a letter box: whoever has the link puts files into the folder, and sees nothing of what is there |
| `trash <login>` / `restore <id>` / `remove <id>` / `empty`, `trash <login> versions <path>` / `restore <path> <id>` | what was removed, and the old versions of a file: brought back, or gone for good |
| `sessions list` / `end <login>` | the browsers signed in and the sessions over SSH, and signing a login out of all of them |
| `peer list` / `add <name> <url> [<secret> [<cert sha-256>]]` / `remove <name>` / `sync` | the other servers this one replicates with, and how far it is with each; `add` without a secret makes one up and shows the line to give the other server; `sync` asks every peer now |
| `who` | who is signed in over SSH — at the command line, over SFTP or as a sync client — and which session is yours |
| `log [debug\|info\|warning\|error\|off]` | how much of the log the console — or this SSH session — shows |
| `help`, `history`, `quit` | from Styx; Ctrl+C and SIGTERM stop the server too |

Without a terminal to type at, the commands come from the input, one per line:
a pipe or a file. Empty lines and lines starting with `#` are skipped. At the
end of the input the server keeps running, as it does under systemd; a `quit`
among the commands stops it.

```powershell
Get-Content setup.txt | dotnet run --project MimirCLI\MimirCLI
```

## The virtual file system

What a login sees is made up per login, at every request:

```
/                 made up: home, and every mount the login may read
├── home/         the login's private directory (data/homes/<login>)
├── shared/       a mount: data/shared, * rw
└── teams/        made up, because a mount lies below it
    └── sales/    a mount: D:\Shares\Sales, alice rw, @family r
```

Mounts a login may not read are not there for it, not even as a name.
Directories Mimir makes up are read-only; mount points and `home` cannot be
moved or removed; a move between two mounts is refused rather than turned into
a copy.

## Repository layout

| Path | What |
|------|------|
| `MimirCLI/` | the program: switches, banner, wiring (`MimirInstance.cs`), the commands in `CLI/CLICommands/`, the command line over SSH in `SSH/`, systemd in `Systemd/` |
| `MimirCLITests/` | its tests: switches, first start, HTTPS, WebDAV, SSH, SFTP, systemd, the commands |
| `docs/` | [running it under systemd](docs/systemd.md) |
| `libs/Mimir/` | the server library and its web frontend — submodule |
| `libs/Hermod/` | HTTP, TLS, SSH, SFTP — submodule |
| `libs/Styx/` | the command line — submodule |
| `libs/MetrologicalCBOR.NET/` | CBOR, for Styx, Hermod's passkeys and sync over SSH — submodule |
| `libs/TOTP.NET/` | time-based one-time passwords, for Hermod — submodule |
| `SECURITY.md` | how to report a vulnerability |

```powershell
dotnet test MimirCLI\MimirCLI.slnx
```

runs the program's and the library's tests;

```powershell
npm --prefix MimirCLI\libs\Mimir\Frontend test
```

the frontend's.

## License

GNU Affero General Public License v3.0 — see [LICENSE](LICENSE).
