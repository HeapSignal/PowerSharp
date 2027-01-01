# Deploy the agent server

The agent server is one process with the web app, the REST API and the doors for [AG-UI, A2A and MCP](agent-protocols.md). This page is about running it for more than one person. To try it, unpack the archive of a release and start the program: it listens on `http://127.0.0.1:5180`, for you alone, and writes the address with its token. Without `DataRoot` the decks go into the folder of your account for the data of applications.

```shell
mkdir agent-server
tar -xzf powersharp-agent-server-<version>-osx-arm64.tar.gz -C agent-server
agent-server/PowerSharp.AgentServer
```

The archive `portable` has no program of its own: start `dotnet agent-server/PowerSharp.AgentServer.dll`.

This page was walked through on 31 December 2026 on macOS, with the archive `portable` of a rehearsal of the release and with small stand-ins for the provider, the model and the proxy: settings, tokens, streams through TLS, a deck, a backup and the data of one person. A real provider, nginx and a clean machine are still to be tried.

## What you need

| Part | Why |
|---|---|
| An OpenID Connect provider | It signs people in and issues the access tokens. The server has no accounts of its own. |
| A proxy with TLS, or a certificate | Tokens must be encrypted on the way. The server refuses to listen for other machines without. |
| A directory on a local disk | The data root: decks, conversations and files. |
| A model with a chat-completions interface | Without one everything works except the agent. |

The release has the server for the installed ASP.NET Core runtime 10 (`portable`) and with a runtime of its own for win-x64, linux-x64, linux-arm64 and osx-arm64. [Check the archive](../dev/release.md#provenance) before you unpack it. There is also a [container recipe](agent-server-container.md).

## Settings

Settings come from `appsettings.json` beside the program, the file of `--config`, variables of the environment that begin with `POWERSHARP_AGENT_SERVER_`, and the command line; the later win. In a variable `__` stands for `:`. The server does not start with a setting that it does not know.

```json
{
  "Urls": "http://127.0.0.1:5180",
  "PublicAddress": "https://decks.example.com",
  "DataRoot": "/var/lib/powersharp",
  "Tls": { "TerminatedByProxy": true },
  "Authentication": {
    "Mode": "bearer",
    "Issuer": "https://login.example.com/",
    "Audience": "powersharp",
    "KeysAddress": "https://login.example.com/keys",
    "ClientId": "powersharp-web"
  },
  "Model": {
    "Address": "https://models.example.com/v1",
    "Name": "<name of the model>",
    "DisplayName": "Our model"
  }
}
```

Give the key of the model as the variable `POWERSHARP_AGENT_SERVER_Model__Key`, or in a file that only the account of the server can read. Secrets have no switch on the command line, because every user of a machine can see that.

## Sign-in

1. Register an API with the provider. Its identifier is the `Audience`.
2. Register the web app as a public client with PKCE and the redirect address `https://decks.example.com/`. Its identifier is the `ClientId`.
3. Set `Issuer` to the exact value of the `iss` claim, and `KeysAddress` to the `jwks_uri` of the provider's `/.well-known/openid-configuration`.
4. Start the server with the settings: `PowerSharp.AgentServer --config /etc/powersharp/server.json`. `/readyz` answers `ready`, and `/api/v1/config` answers 401 without a token.

The web app signs people in through the provider with these values. It gets them from the server, and which part of its settings the server gives before the sign-in is not decided yet: until then the web app of a server in the mode `bearer` says that it does not know where to sign in. Programs that bring a token of the provider work.

A person is the value of the claim `sub`. Set `Authentication:PrincipalClaim` when your provider has a better identifier that never changes, and do not change it later: the decks belong to that value. `ReadScope`, `WriteScope` and `ExportScope` below `Authentication` name the scopes that a token needs for reading, for changes and for exports; without them a valid token may do everything with the decks of its person.

## Proxy

The answers of the agent are streams that go on for minutes. The proxy must pass each part on at once, must not end a quiet stream early, and must allow the size of your decks. For nginx:

```nginx
server {
    listen 443 ssl;
    http2 on;
    server_name decks.example.com;
    ssl_certificate     /etc/ssl/decks.pem;
    ssl_certificate_key /etc/ssl/decks.key;

    location / {
        proxy_pass http://127.0.0.1:5180;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header Connection "";
        proxy_buffering off;
        proxy_request_buffering off;
        proxy_read_timeout 1h;
        client_max_body_size 520m;
    }
}
```

The proxy keeps the `Host`: the server answers only for the host of `PublicAddress` and the names in `AllowedHosts`. Leave the security headers of the server as they are. When the web app comes from another origin, add that to `AllowedOrigins`.

Without a proxy the server speaks TLS itself: `Urls` with `https://*:443`, `Tls:Certificate` with a PKCS #12 file, and its password in `POWERSHARP_AGENT_SERVER_Tls__CertificatePassword`.

## Data and backups

- Everything is below `DataRoot`. One process at a time can use it; a second one does not start. Use a local disk with encryption, and give no other account access: the decks in it are not encrypted by the server.
- For a backup stop the server and copy the directory, or take a snapshot of the file system. Restore the whole directory, never parts.
- `--principal-data <ID>` lists what is stored for one person while the server is stopped, and `--delete-all-of-it` with it deletes that. The ID is the value of the claim. Give the settings of the server too, which name the provider: `PowerSharp.AgentServer --config /etc/powersharp/server.json --principal-data alice`.

## Limits

`Limits` has the numbers for runs, streams, requests, uploads and workspaces of each person, and `Limits:Runs` that for all. The defaults suit a team. `client_max_body_size` of the proxy must be a little more than `Limits:DeckUploadBytes` (512 MB when you set nothing), or the proxy refuses a large deck before the server can say why. Keep `http2 on`: with HTTP/1.1 a browser has six connections for all tabs of a server, and each deck that somebody looks at holds one of them.

## What the server protects from, and what it does not

The whole [threat model](../security/threat-model.md) covers the server as components C18 and C19. In short:

| Threat | What the server does | What is left to you |
|---|---|---|
| Somebody without a right | Checks issuer, audience, keys and time of every token; answers for the decks of others as if they did not exist | The accounts, scopes and lifetimes of your provider |
| Text in a deck or from another agent that gives orders | It is data: it changes no tool, right, limit or approval. The agent has no tool for files, programs or the network | Read what you approve. A model can still be led to poor changes that are allowed |
| A page of another site | Checks host and origin, sends a strict content security policy, delivers files as downloads | TLS, and no other application on the same origin |
| Overload | Limits for each person and in total | Limits for each address in the proxy |
| Leaks | Logs have identifiers and no content, unless `LogContent` is on | Access to the data root, the logs and the backups; the terms of the provider of the model, which gets the content of the decks that people work on |

## Upgrade

1. Read the notes of the release, in particular the breaking changes.
2. Stop the server. It ends the runs and saves every workspace (`ShutdownTimeoutSeconds`).
3. Copy the data root. A newer server can change the format of its files, and there is no way back without the copy.
4. Unpack the new version into a new folder, start it with the same settings, and look at `/readyz`.

Tabs that were open have the old web app until they are loaded again. A setting that no longer exists stops the start with its name.
