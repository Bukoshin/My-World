# Isolated test image for R2: .NET 8 SDK (R1 server and tests) plus Node.js with native WebSocket.
# Nothing is started here; run.ps1 runs the tests in a container with --network none (loopback only).
# Base images are pinned by their multi-arch index digest (read 2026-12-03 with
# `docker buildx imagetools inspect`); the tag only documents what the digest was. To update, read the new
# digest the same way, rebuild and rerun run.ps1 completely.
FROM docker.io/library/node:24-bookworm-slim@sha256:f3690d9da7fcdea20facb2f14f08cbd0f6e442164d8b4bae44f11e850597b48f AS node
FROM mcr.microsoft.com/dotnet/sdk:8.0@sha256:1b955f179b02df4f0eb5fadedaa898cbe44d620a64aab52eec72c8e91d1355b5
COPY --from=node /usr/local/bin/node /usr/local/bin/node
RUN node --version && git --version && dotnet --version
