# `config/` — logins, mounts, certificate

What the server reads at every start. A first start that finds a file missing
makes it, and the banner says what it made.

| File | What it is | In git? |
|------|------------|---------|
| `users.json` | The logins: name, groups, and the password as a PBKDF2-SHA256 hash (PHC string, 600 000 iterations). The first start makes the login `admin` in the group `admins`, with a password it shows **once**. `user` at the prompt changes this file. | no — ignored |
| `mounts.json` | The directories of the server that are shared, where each appears in the virtual file system, and who may read (`r`) or write (`rw`) it: a login by name, a group as `@group`, everybody as `*`. The first start makes `/shared` → `data/shared` for everybody to read and write. `mount` at the prompt changes this file. | yes — paths and names only |
| `server.pfx` | The TLS certificate and its private key, PKCS#12, with the password `Configuration.CertificatePassword`. The first start makes a **self-signed** one for the hostname; replace it with a real one before the server is reachable from outside, or give `--certificate <file.pfx>`. | no — ignored |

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
