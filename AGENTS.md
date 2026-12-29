# Working on MimirCLI

MimirCLI is a file server run from a console. This repository is the thin
program around the library [Mimir](libs/Mimir/README.md), which holds almost
everything the server does. Use English for code, comments, documentation, log
lines and commit messages.

## Find the right repository

Everything in `libs/` is a git submodule with a repository of its own. Clone
with `--recurse-submodules`.

| What you want to change | Where |
| --- | --- |
| Switches, banner, first start, prompt commands, systemd, the console log | `MimirCLI/`, tests in `MimirCLITests/` |
| Virtual file system, logins, mounts, HTTP API, WebDAV, SFTP, links, passkeys, trash, replication | `libs/Mimir/Mimir/`, tests in `libs/Mimir/MimirTests/` |
| The page in the browser | `libs/Mimir/Frontend/`, TypeScript without a framework |
| The library of the sync clients | `libs/Mimir/MimirSyncClient/`; its program is [MimirSyncClientCLI](https://github.com/Vanaheimr/MimirSyncClientCLI) |
| HTTP, TLS, SSH, WebAuthn, DNS | `libs/Hermod/` |
| Tab completion and the base of the prompt | `libs/Styx/` |

In `MimirCLI/`, `MimirInstance.cs` wires the server together, `ServerSettings.cs`
reads the switches, `Configuration.cs` holds the defaults, and every prompt
command is a class in `CLI/CLICommands/`. In Mimir, every way in (HTTP, WebDAV,
SFTP, sync) goes through `VirtualPath` and `FileSystemView`. Rights are decided
there and nowhere else.

## Build and test

You need the .NET 11 SDK and Node.js 22.18 or newer. The build of Mimir runs
`npm install` and webpack itself; `-p:SkipFrontendBuild=true` leaves both out
and embeds what `Frontend/dist` holds.

```sh
dotnet build MimirCLI.slnx --configuration Release
dotnet test MimirCLI.slnx --configuration Release --no-build
npm --prefix libs/Mimir/Frontend run typecheck
npm --prefix libs/Mimir/Frontend test
```

- `dotnet test MimirCLI.slnx` runs the tests of the program and of Mimir. Those
  of Hermod, Styx, MetrologicalCBOR.NET and TOTP.NET are in their submodules:
  run them when you change something there.
- Run one test class with `--filter FullyQualifiedName~MimirSshServerTests`.
- CI runs on Windows and Debian 13. Signals, file permissions and symbolic links
  behave differently on the two, and some tests are skipped on one of them.
- To try the server, give it directories and ports of its own:
  `dotnet run --project MimirCLI -- --config <dir> --data <dir> --web-port 0 --ssh-port 0`.
  The banner names the ports, and the first start shows the password of `admin`
  once.

## Rules to keep

- **Closed by default.** The server listens on localhost until a switch says
  otherwise. A new way in needs a switch, a limit on wrong attempts and a line
  in the log.
- **A name is not given away.** What a login may not read is `NotFound`, not
  `AccessDenied`.
- **Secrets stay secret.** Passwords, one-time password secrets, tokens and keys
  go into no log line, exception or test output. Files that hold them are
  readable by the server's user alone, and are listed in `.gitignore` and
  [config/README.md](MimirCLI/config/README.md).
- **What a client sent is not trusted in the log.** The log is shown on
  terminals. Put such text through `MimirServer.Printable` first, which also
  cuts it short. `CLILogger` takes out control characters once more, for all
  lines.
- **fail2ban reads the log.** The lines of failed sign-ins match the filter in
  [README.md](README.md#on-the-internet). Change both together, or neither.
- **The HTTP API is a contract.** The browser, the sync clients, other servers
  and MimirConformanceTests rely on its messages, type names and status codes.
  Add to it, and do not change what is there without asking.
- **Servers of different versions replicate.** An older one ignores documents it
  does not know and does not hand them on. Say so where a new kind of document
  needs all servers updated first.
- **No FISH and no SCP.** Files over SSH are SFTP. This was decided on purpose.
- *Replication* is between servers, *sync* is between a client and the servers.
  Keep the two words apart.

## Style

Follow the code around you: framework type names (`String`, `Int32`, `Boolean`),
aligned columns, `#region` blocks, parameters in PascalCase and XML
documentation in plain words. New files start with the licence header of the
existing ones. Keep the line endings of a file as they are; `*.sh` must be LF.

A comment says why, not what. The banner and the help keep to 80 columns.

## Prepare the change

- Add a test that fails without the change.
- A new switch or prompt command also goes into `Usage.cs` or the command's
  `Help()`, and into [README.md](README.md). Changes to Mimir go into
  [its README](libs/Mimir/README.md).
- A change in a submodule is committed and pushed there first. Only then does
  this repository move its pointer. MimirSyncClientCLI pins the same libraries.
- Commit messages say in the first line what is different now.
- Commit and push only when you are asked to.
- Say which checks you ran and which you left out. If something fails only under
  load, run it again alone and report both results.
- Vulnerabilities are reported privately. See [SECURITY.md](SECURITY.md).
