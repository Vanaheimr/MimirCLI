# MimirCLI as a systemd service

These steps set up the file server on a Linux machine with systemd. It then:

* starts at boot and is restarted if it crashes,
* runs as a user of its own and sees the rest of the system read-only,
* writes its log into the journal,
* is reached at its command line over SSH, as there is no console.

The commands below are for that Linux machine.


## What the service does

* **Its own user and files.** It runs as a user made for it
  (`DynamicUser=yes`). The logins, the mounts, the certificate, the SSH keys
  and the private directories of the logins are in `/var/lib/mimir` —
  `config/` and `data/` — which belongs to the service alone.
* **No password in the journal.** The password a first start makes up for
  `admin` goes into `/var/lib/mimir/first-start.txt` instead (step 5).
* **No prompt.** systemd gives the server no terminal. Its command line is
  served over SSH, on 127.0.0.1 port 8022 by default, for the logins of
  `@admins` with a key.
* **Ready when it is.** The unit is `Type=notify`: the server tells systemd
  `READY=1` once its HTTPS and SSH ports are bound, not merely once the
  process started. Until then `systemctl start` waits, and so do units
  ordered after this one. `systemctl status` shows its status line,
  `Serving https://files.example.org:8443/`.
* **Stopping.** `systemctl stop` sends SIGTERM. The server says `STOPPING=1`,
  tells the sessions over SSH, and exits with 0.
* **No socket unit.** Hermod's HTTP server binds its port itself and cannot
  take one handed over by systemd yet. For the default port 8443 nothing needs
  one; a port below 1024 gets `CAP_NET_BIND_SERVICE` in the unit.


## 1. Build it

The build needs the .NET 11 SDK and Node.js 22.15 or newer, for the frontend.
Build on any machine that has them; the target machine needs only the .NET 11
runtime.

```
git clone --recurse-submodules https://github.com/Vanaheimr/MimirCLI.git
cd MimirCLI
dotnet publish MimirCLI --configuration Release --runtime linux-x64 --self-contained false --output publish/mimir
```

Use `--runtime linux-arm64` for an ARM machine, and `--self-contained true` for
a machine without the .NET runtime. Copy the result to the target machine:

```
sudo mkdir -p /opt/mimir
sudo cp -r publish/mimir/. /opt/mimir/
```


## 2. Bring your SSH key

The command line over SSH lets in only logins of `@admins`, with a key. Put
your public key where the service can read it:

```
sudo mkdir -p /etc/mimir
sudo cp ~/.ssh/id_ed25519.pub /etc/mimir/admin.pub
sudo chmod 644 /etc/mimir/admin.pub
```


## 3. Write the service unit

`--systemd-unit` writes the unit to stdout instead of starting the server.
Every other switch on the same command line ends up on its `ExecStart=` line,
with relative paths made absolute. Unless a switch says otherwise, `--config`
and `--data` point into `/var/lib/mimir`.

```
/opt/mimir/MimirCLI \
    --hostname files.example.org \
    --web-listen any \
    --authorize-ssh-key admin=/etc/mimir/admin.pub \
    --systemd-unit \
  | sudo tee /etc/systemd/system/mimir.service
```

`--web-listen any` lets other machines in. Without it the web port listens on
localhost only, which is right behind a reverse proxy on the same machine and
nowhere else; the unit says so in a comment at its top.

Look at the unit before you go on. The comments at its top say the same as
this page, in short.

**Mounts outside `/var/lib/mimir`.** The service sees the system read-only.
It can read a directory it is to share, where the directory's permissions let
its user in; one it is to write needs a `ReadWritePaths=` line in the unit as
well. `DynamicUser=` makes
up a new user, so a directory of your own is easiest with a `User=` and
`Group=` of your choosing instead:

```
ReadWritePaths=/srv/files
```


## 4. Start it

```
sudo systemctl daemon-reload
sudo systemctl enable --now mimir.service
```

Then check that it runs and answers:

```
systemctl status mimir
journalctl -u mimir -f
curl -k https://localhost:8443/api/v1/status
```


## 5. The first password

The first start creates the login `admin` with a made-up password. At a
terminal, the banner shows it once. Under systemd, the banner goes into the
journal, which the groups `adm` and `systemd-journal` can read and which is
kept for months. So the password does not go there: the server writes it to
`first-start.txt` in its state directory, a file only the service can read.
Read it once, then delete it:

```
sudo cat /var/lib/mimir/first-start.txt
sudo rm /var/lib/mimir/first-start.txt
```

Then sign in with your key, and set the password you want there:

```
ssh -p 8022 admin@127.0.0.1
```

At that prompt, `status`, `user`, `mount`, `sessions` and `who` work as at a
terminal; `user passwd admin` gives `admin` a password of your choosing.


## 6. A real certificate

The first start generates a self-signed certificate. For one from Let's
Encrypt, add `--web-port 443 --acme <e-mail>` to the switches in step 3 —
`--acme` needs the `--web-listen any` that is there already: the unit
then gets `CAP_NET_BIND_SERVICE`, and the certificate is proven on port 443 and
renewed while the service runs, kept in `/var/lib/mimir/config/acme/`. Port 443
has to be reachable from the Internet; port 80 is not needed.
`journalctl -u mimir` and `status` over SSH say when it is in place.

Or give the service a PKCS#12 file it can read with `--certificate` and
`--certificate-password` in step 3, or replace
`/var/lib/mimir/config/server.pfx` and restart the service.


## Updating

```
sudo systemctl stop mimir.service
sudo cp -r publish/mimir/. /opt/mimir/
sudo systemctl start mimir.service
```

What the server keeps in `/var/lib/mimir` stays across updates. If the
switches changed, write the unit again, as in step 3, then run
`sudo systemctl daemon-reload`.


## Removing it

```
sudo systemctl disable --now mimir.service
sudo rm /etc/systemd/system/mimir.service
sudo systemctl daemon-reload
sudo rm -rf /opt/mimir /etc/mimir
```

The logins' files and the keys stay in `/var/lib/private/mimir` until you
delete them yourself.


## Under the hood

The server does not use libsystemd:

* [SystemdService](../MimirCLI/Systemd/SystemdService.cs) reads
  `INVOCATION_ID`, `STATE_DIRECTORY` and `NOTIFY_SOCKET`, and does what
  sd_notify(3) does: one datagram to `NOTIFY_SOCKET` — a path, or `@` and the
  name of an abstract socket — with `READY=1` and a `STATUS=` once the server
  has started, and `STOPPING=1` when it stops. `FirstStartFile` writes
  `first-start.txt` with mode 0600.
* [SystemdUnit](../MimirCLI/Systemd/SystemdUnit.cs) writes the unit for
  `--systemd-unit`.

The tests check, on Linux, that `READY=1` arrives once both ports answer and
`STOPPING=1` when the server stops, and that `first-start.txt` is 0600 and its
password not in the banner.
