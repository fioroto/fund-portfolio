# Build from the root of the repository: docker build --file deploy/Dockerfile --tag fund-portfolio-ingestion .
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /source

# The packages have a layer of their own, which only changes with the project files.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FundPortfolio.Ingestion/FundPortfolio.Ingestion.csproj src/FundPortfolio.Ingestion/
# BuildKit fills it in. Other builders do not, and most nodes are amd64.
ARG TARGETARCH
RUN dotnet restore src/FundPortfolio.Ingestion --arch ${TARGETARCH:-amd64}

COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/FundPortfolio.Ingestion --no-restore --arch ${TARGETARCH:-amd64} --no-self-contained --output /app -p:UseAppHost=false

# No shell, no package manager and no root. "extra" has the languages and the time zones.
FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled-extra
WORKDIR /app
# The disk is read-only, and .NET diagnostics would write to it.
ENV DOTNET_EnableDiagnostics=0
COPY --from=build /app ./
USER $APP_UID
ENTRYPOINT ["dotnet", "FundPortfolio.Ingestion.dll"]
CMD ["ingest"]
