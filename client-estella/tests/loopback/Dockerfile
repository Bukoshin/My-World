# Isolated test image for R2: .NET 8 SDK (R1 server and tests) plus Node.js with native WebSocket.
# Nothing is started here; run.ps1 runs the tests in a container with --network none (loopback only).
FROM node:24-bookworm-slim AS node
FROM mcr.microsoft.com/dotnet/sdk:8.0
COPY --from=node /usr/local/bin/node /usr/local/bin/node
RUN node --version && git --version
