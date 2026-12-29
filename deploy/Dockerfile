# Build from the root of the repository: docker build --file deploy/Dockerfile --tag fund-portfolio-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /source

# The packages have a layer of their own, which only changes with the project files.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FundPortfolio.Api/FundPortfolio.Api.csproj src/FundPortfolio.Api/
# BuildKit fills it in. Other builders do not, and most nodes are amd64.
ARG TARGETARCH
RUN dotnet restore src/FundPortfolio.Api --arch ${TARGETARCH:-amd64}

COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/FundPortfolio.Api --no-restore --arch ${TARGETARCH:-amd64} --no-self-contained --output /app -p:UseAppHost=false

# No shell, no package manager and no root. "extra" has the languages, which SqlClient needs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
# The disk is read-only, and .NET diagnostics would write to it.
ENV DOTNET_EnableDiagnostics=0
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
# Alone it serves the API. With "migrate" it creates or updates the tables and leaves.
ENTRYPOINT ["dotnet", "FundPortfolio.Api.dll"]
