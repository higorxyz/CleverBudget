# syntax=docker/dockerfile:1

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Restaura dependências numa camada própria: só refaz quando algum .csproj muda.
COPY CleverBudget.sln ./
COPY CleverBudget.Api/CleverBudget.Api.csproj CleverBudget.Api/
COPY CleverBudget.Application/CleverBudget.Application.csproj CleverBudget.Application/
COPY CleverBudget.Core/CleverBudget.Core.csproj CleverBudget.Core/
COPY CleverBudget.Infrastructure/CleverBudget.Infrastructure.csproj CleverBudget.Infrastructure/
RUN dotnet restore CleverBudget.Api/CleverBudget.Api.csproj

COPY . .
RUN dotnet publish CleverBudget.Api/CleverBudget.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    # Porta padrão; o Render sobrescreve com a variável PORT.
    PORT=8080 \
    # GC de workstation e modo econômico: cabem melhor nos 512 MB / 0,1 vCPU do plano gratuito.
    DOTNET_gcServer=0 \
    DOTNET_GCConserveMemory=5 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

COPY --from=build /app/publish .

# Usuário sem privilégios já incluído na imagem oficial do .NET.
USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "CleverBudget.Api.dll"]
