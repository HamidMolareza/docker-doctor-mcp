FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY docker-doctor-mcp.sln .
COPY src/DockerDoctor.Core/DockerDoctor.Core.csproj src/DockerDoctor.Core/
COPY src/DockerDoctor.Infrastructure/DockerDoctor.Infrastructure.csproj src/DockerDoctor.Infrastructure/
COPY src/DockerDoctor.Mcp/DockerDoctor.Mcp.csproj src/DockerDoctor.Mcp/
RUN dotnet restore

COPY src/ src/
RUN dotnet publish src/DockerDoctor.Mcp/DockerDoctor.Mcp.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .

ENTRYPOINT ["./docker-doctor-mcp"]
