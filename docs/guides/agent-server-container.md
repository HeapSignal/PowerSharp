# Run the agent server in a container

The image has the agent server and the web app of a release. The recipe is [apps/agent-server/Containerfile](../../apps/agent-server/Containerfile); the settings behind it are in the [deployment guide](agent-server-deployment.md).

The release workflow builds the image from the archive, starts it and loads the first page (`.github/workflows/_containers.yml`). PowerSharp publishes no image: build your own, so that you decide when the base image is updated.

## Build

Download `powersharp-agent-server-<version>-portable.tar.gz` and `SHA256SUMS` of a release into an empty folder, and check them:

```shell
sha256sum --check --ignore-missing --strict SHA256SUMS
gh attestation verify powersharp-agent-server-1.0.0-portable.tar.gz --repo <owner>/<repo>
```

Copy the `Containerfile` into the folder and build:

```shell
docker build -f Containerfile --build-arg VERSION=1.0.0 -t powersharp-agent-server .
```

- The base image is the ASP.NET Core runtime 10. For a deployment name it by digest, and build again when it gets security updates.
- The image has no fonts. Add those of your decks if pictures and PDF files have to look the same; the server measures and draws text with the fonts that it finds.
- The server runs as the user of the base image without rights (`APP_UID`). Its data goes into the volume `/data`, and everything else can be read-only.

## Run behind a proxy

A container that other machines reach needs bearer tokens, and the server does not start without them. The proxy in front of it speaks TLS:

```shell
docker run -d --name powersharp --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges \
  -v powersharp-data:/data --env-file server.env -p 127.0.0.1:5180:5180 powersharp-agent-server
```

`server.env`, which only the administrator can read:

```text
POWERSHARP_AGENT_SERVER_Urls=http://*:5180
POWERSHARP_AGENT_SERVER_PublicAddress=https://decks.example.com
POWERSHARP_AGENT_SERVER_Tls__TerminatedByProxy=true
POWERSHARP_AGENT_SERVER_Authentication__Mode=bearer
POWERSHARP_AGENT_SERVER_Authentication__Issuer=https://login.example.com/
POWERSHARP_AGENT_SERVER_Authentication__Audience=powersharp
POWERSHARP_AGENT_SERVER_Authentication__KeysAddress=https://login.example.com/keys
POWERSHARP_AGENT_SERVER_Authentication__ClientId=powersharp-web
POWERSHARP_AGENT_SERVER_Model__Address=https://models.example.com/v1
POWERSHARP_AGENT_SERVER_Model__Name=<name of the model>
POWERSHARP_AGENT_SERVER_Model__Key=<key>
```

Without the three `Model` settings the server starts and does everything except runs of the agent; `/readyz` then answers 503.

## Try it on your own computer

Without bearer tokens the server listens on the loopback address only. Inside a container that address is not the one of your computer, so the container needs the network of the host, which works on Linux:

```shell
docker run --rm --network host --read-only --tmpfs /tmp -v powersharp-data:/data powersharp-agent-server
```

The server writes the address with its token. On Windows and macOS use the archive for your system instead, which needs no container.

## Health and shutdown

| Address | Use |
|---|---|
| `/healthz` | Is the process alive? Restart the container when it does not answer. |
| `/readyz` | Can it work? It answers 503 while the store cannot be written or no model is configured. |

Give the container at least 30 seconds to stop (`docker stop --time 30`): the server ends its runs and saves every workspace first (`ShutdownTimeoutSeconds`, 20 by default). One container at a time can use a volume.
