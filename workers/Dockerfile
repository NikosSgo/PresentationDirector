FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
USER root
RUN apt-get -o Acquire::ForceIPv4=true update \
    && apt-get -o Acquire::ForceIPv4=true install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["DirectorWorkers.Contracts/DirectorWorkers.Contracts.csproj", "DirectorWorkers.Contracts/"]
COPY ["DirectorWorkers/DirectorWorkers.csproj", "DirectorWorkers/"]
RUN dotnet restore "DirectorWorkers/DirectorWorkers.csproj"
COPY . .
WORKDIR "/src/DirectorWorkers"
RUN dotnet build "./DirectorWorkers.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./DirectorWorkers.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "DirectorWorkers.dll"]
