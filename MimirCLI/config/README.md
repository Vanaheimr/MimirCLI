# `config/` — logins, mounts, links, certificate, SSH keys, peers

What the server reads at every start. A first start that finds a file missing
makes it, and the banner says what it made.

| File | What it is | In git? |
|------|------------|---------|
| `users.json` | The logins: name, groups, and the password as a PBKDF2-SHA256 hash (PHC string, 600 000 iterations). The first start makes the login `admin` in the group `admins`, with a password it shows **once**. `user` at the prompt changes this file. | no — ignored |
| `mounts.json` | The directories of the server that are shared, where each appears in the virtual file system, and who may read (`r`) or write (`rw`) it: a login by name, a group as `@group`, everybody as `*`. The first start makes `/shared` → `data/shared` for everybody to read and write. `mount` at the prompt changes this file. | yes — paths and names only |
| `shares.json` | The links for people without a login: whose, of what, until when, the password as PBKDF2 hash — and of the link itself only the SHA-256 of its token, so this file gives no link away. Made with the first link; the share button, `share` at the prompt and `user remove` change it. | no — ignored |
| `ssh/ssh_host_ed25519_key` | The SSH host key, made by the first start that serves SSH. Clients remember it: a new one makes the server another machine to them. | no — ignored |
| `totp/<login>.json` | A login's one-time password secret, as Hermod's TOTPConfig: a client signs in with time-based one-time passwords of it — over HTTPS and over SSH. `user totp <login> new` writes it and shows the secret once. A key, not a hash: readable by the server's user alone. | no — ignored |
| `ssh/authorized/<login>` | A login's SSH keys, one per line as OpenSSH's authorized_keys has them. `user keys` at the prompt and `--authorize-ssh-key` write it; read again at every sign-in, so a key added by hand counts at once. | no — ignored |
| `passkeys/<login>.json` | A login's passkeys: their public keys, names and the host name each is for. No secret — those stay with the authenticators — but who may write here signs in as anybody. Made in the browser; `user passkeys` at the prompt lists and removes them. | no — ignored |
| `peers.json` | The other servers this one replicates with: name, URL, the secret both share and, for a self-signed certificate, its SHA-256. `peer` at the prompt changes it. A peer may change every file and login here. | no — ignored |
| `replication/` | `node.json`, this server's id, and `journal.jsonl`, the state of everything it replicates; `cursors.json`, how far it is with each peer; `incoming/`, files on their way. Copied to another machine, remove `node.json` there for an id of its own. | no — ignored |
| `first-start.txt` | Under systemd only, where the state directory is not given: the password the first start made up, instead of the journal. Read it once, then delete it. | no — ignored |
| `server.pfx` | The TLS certificate and its private key, PKCS#12, with the password `Configuration.CertificatePassword`. The first start makes a **self-signed** one for the hostname; replace it with a real one before the server is reachable from outside, give `--certificate <file.pfx>`, or `--acme <e-mail>`. With `--acme` it is shown only until the certificate from Let's Encrypt is there. | no — ignored |
| `acme/` | With `--acme`: `account.pem`, the key of the account at the ACME certificate authority — which *is* the account — and `fullchain.pem` and `privkey.pem`, the certificate from it with its key, as certbot names them. Renewed while the server runs; a restart asks for nothing until it is due. | no — ignored |

## `users.json` prepared

A server that is to start without anybody at its console — in a test, from a
script — finds its logins prepared, and makes up none. The format is the one
`Accounts` of the Mimir library writes; the simplest way to make one is that
library itself: `new Accounts("config/users.json").Add("admin", password, [ "admins" ])`.
By hand:

```json
{
  "accounts": [
    {
      "login":    "admin",
      "password": "$pbkdf2-sha256$i=600000$<salt>$<hash>",
      "groups":   [ "admins" ],
      "created":  "2026-12-13T00:00:00+00:00"
    }
  ]
}
```

`password` is a PHC string as Hermod's `SecurePassword` writes it, or `null`
for a login that signs in with an SSH key only. A key for the command line
over SSH goes into `ssh/authorized/admin`, or comes with
`--authorize-ssh-key admin=<file.pub>`.

## `mounts.json` by hand

```jsonc
{
  "mounts": [
    // Relative directories are below the data directory (--data).
    { "path": "/shared",       "directory": "shared",             "access": { "*": "rw" } },

    // Another disk, for the family to write and everybody else to read.
    { "path": "/photos",       "directory": "/mnt/photos",        "access": { "@family": "rw", "*": "r" } },

    // Below a directory of Mimir's own: /teams itself is made up, and shows
    // only what is visible below it.
    { "path": "/teams/sales",  "directory": "D:\\Shares\\Sales",  "access": { "alice": "rw", "bob": "r" } }
  ]
}
```

The rules a mount has to keep — `mount add` refuses what breaks them, and a
start refuses a file that does:

- it is not `/` and not `/home` or below: `/home` is every login's private
  directory, in `data/homes/<login>`;
- no mount is inside another;
- a directory that is not there is no reason to refuse a start: a disk may
  simply not be mounted yet. Logins still see the mount, and are told it is
  unavailable; the banner says so too.

A change made at the prompt counts at once, for sessions already open as well.
A change made by hand counts at the next start.

Nothing here is read from environment variables. To change a default for good,
edit [`Configuration.cs`](../Configuration.cs) and rebuild; to change one for a
single start, use a switch — `--config <dir>` puts this folder elsewhere. `-h`
lists them all.
