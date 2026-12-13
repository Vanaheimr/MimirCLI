# MimirCLI

A file server in the spirit of Dropbox and ownCloud, run from a console: every
login has a private directory, the server shares further directories — on any
disk — with the logins, groups or everybody it is told to, and a browser shows
what is there.

What the server *is* lives in the library [Mimir](libs/Mimir/README.md); this
repository is the thin program around it, in the style of the other Vanaheimr
CLIs: defaults in code ([`Configuration.cs`](MimirCLI/Configuration.cs)),
switches for one start, a banner that says what matters, and a command line
with Tab completion while the server runs.

> **Status: phase 1 and 2 of the work plan.** The server starts, serves its
> web frontend and a status API over HTTPS, and keeps logins, mounts and the
> virtual file system — which the prompt already uses (`ls <login>`). Signing
> in, listing, uploading and downloading over HTTP come next, then the file
> browser, share links, WebDAV, SFTP/FISH and sync. Not for the Internet yet.

## Run it

```powershell
git clone --recurse-submodules https://github.com/Vanaheimr/MimirCLI.git
```

```powershell
dotnet run --project MimirCLI\MimirCLI
```

The first build runs `npm install` and webpack for the frontend in
`libs/Mimir/Frontend`, so Node.js 22 or newer has to be on the PATH. The first
start makes what it does not find — and says so in its banner:

- the login `admin` (group `admins`) with a password shown **once**,
- the mount `/shared` → `MimirCLI/data/shared`, for every login to read and write,
- a self-signed TLS certificate for `localhost`.

Then <https://localhost:8443/> answers (the browser will warn about the
self-signed certificate). Everything it writes is in `MimirCLI/config/` and
`MimirCLI/data/` — see [`config/README.md`](MimirCLI/config/README.md).

```powershell
dotnet run --project MimirCLI\MimirCLI -- --help
```

lists the switches (all commands here are run from the folder the clone was
made in): hostname, port, listen address, certificate, the
configuration and data directories, `--frontend <dir>` to serve the frontend
from `npm run watch` instead of the built-in one, and the console log level.

## At the prompt

| Command | What it does |
|---------|--------------|
| `status` | since when it runs, where it answers, its logins and mounts |
| `config` | the banner once more |
| `user list` / `add <login> [<pw>]` / `passwd <login> [<pw>]` / `groups <login> [<group>…]` / `remove <login>` | the logins; without a password one is made up and shown once |
| `mount list` / `add <path> <dir>` / `remove <path>` / `grant <path> <login\|@group\|*> r\|rw\|none` | the shared directories and who may read or write them |
| `ls <login> [<path>]` | what a login sees in the virtual file system |
| `log [debug\|info\|warning\|error\|off]` | how much of the log the console shows |
| `help`, `history`, `quit` | from Styx; Ctrl+C and SIGTERM stop the server too |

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
| `MimirCLI/` | the program: switches, banner, wiring (`MimirInstance.cs`), the commands in `CLI/CLICommands/` |
| `MimirCLITests/` | its tests: switches, first start, HTTPS, the commands |
| `libs/Mimir/` | the server library and its web frontend — submodule |
| `libs/Hermod/` | HTTP, TLS, SSH, SFTP — submodule |
| `libs/Styx/` | the command line — submodule |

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
