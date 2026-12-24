# syntax=docker/dockerfile:1
# Admin BFF. Build from the repository root:  docker build -f src/ChefLan.Admin.Bff/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore from the project file alone first, so this layer is cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ChefLan.Admin.Bff/ChefLan.Admin.Bff.csproj src/ChefLan.Admin.Bff/
RUN dotnet restore src/ChefLan.Admin.Bff/ChefLan.Admin.Bff.csproj

COPY src/ChefLan.Admin.Bff/ src/ChefLan.Admin.Bff/
RUN dotnet publish src/ChefLan.Admin.Bff/ChefLan.Admin.Bff.csproj \
      -c Release --no-restore -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# Data Protection keys: mount a volume here, or every redeploy signs everyone out. A new named volume takes this
# directory's ownership.
RUN mkdir /keys && chown $APP_UID /keys

USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Bff__DataProtectionKeysPath=/keys \
    DOTNET_NOLOGO=1
EXPOSE 8080

ENTRYPOINT ["dotnet", "ChefLan.Admin.Bff.dll"]
