# 7. Encrypted secrets and connections

**Status:** accepted. Replaces parts of [ADR 3](0003-configuration-order.md).

## Context

The API key for the weather was stored as plain text. Anyone who could read the settings file, for example in a backup, also had the key. Connections to RabbitMQ were not encrypted. On the same computer, this is acceptable. Over a network, others could read the password and all notifications.

The settings file was also a copy of all defaults. Improved defaults of a new version never reached existing users.

## Decision

### Stored secrets

The password for RabbitMQ and the API key are encrypted with the **data protection of Windows (DPAPI)** for the current user. Windows derives the key from the user's account, so the app does not have to store one. The Credential Manager offers the same protection. But then, the settings would be in two places, and user secrets and environment variables would need special cases.

- Encrypted values start with `dpapi:`. Values without this prefix are used as they are, so user secrets and environment variables still work.
- A secret that cannot be decrypted is treated as empty. The app starts and asks the user to enter it again.
- The file of an earlier version is updated at startup. There is deliberately **no backup copy**, because it would still contain the secrets as plain text.
- The file only contains values that differ from the defaults.

### Connections

- TLS 1.2 and 1.3 are supported. The certificate and the name of the server are always checked. There is no option to turn this off.
- For a private certificate authority, the user selects its certificate. Only this authority is then trusted. A certificate that it has issued for another purpose, for example for a client, is not accepted as the server.
- **Connections to other computers without TLS are refused** before the password is sent. Advanced users can allow them in the settings file, but not in the app.
- There is no default password for RabbitMQ. Docker Compose needs one in `.env` and refuses the earlier public password `deskduck`. Without this, every account on the computer could use the broker.
- `docker-compose.tls.yml` adds an encrypted port for other computers. It uses its own volume, because RabbitMQ only applies a password to new data. Otherwise, a password from the time before could still be valid.
- `eng/new-broker-certificates.cs` creates the certificates. It never saves the key of the authority, so nobody can use it to create more certificates. On Linux and macOS, only the owner can read the key of the server. The container copies it as root to a folder that only RabbitMQ can read.

## Consequences

- Other users and other computers cannot read the secrets. **Other programs of the same user can**, because Windows also decrypts the data for them. Without a separate password, a desktop app cannot prevent this.
- After a move to another computer, the secrets have to be entered again.
- The certificates are valid for two years. After that, they have to be created and distributed again.
- Data protection only exists on Windows. On Linux, the command line uses environment variables.
