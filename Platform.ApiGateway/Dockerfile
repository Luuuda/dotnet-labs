# Лаб. 10: багатоетапний Dockerfile API Gateway (YARP). Збирати з кореня репозиторію:
#   docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .
# Адреси сервісів — змінні services__<ім'я>__http__0 (ConfigMap gateway-config, у тому ж форматі, що й Aspire),
# ключ підпису JWT — Jwt__SecretKey (Secret gateway-secrets). Код Gateway для Kubernetes не змінюється.

# ---- Етап 1: збірка (спершу *.csproj → restore окремим шаром, що кешується)
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["Directory.Build.props", "./"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
COPY ["Platform.ApiGateway/Platform.ApiGateway.csproj", "Platform.ApiGateway/"]
RUN dotnet restore "Platform.ApiGateway/Platform.ApiGateway.csproj"
COPY ["Platform.ServiceDefaults/", "Platform.ServiceDefaults/"]
COPY ["Platform.ApiGateway/", "Platform.ApiGateway/"]
WORKDIR "/src/Platform.ApiGateway"
RUN dotnet build "Platform.ApiGateway.csproj" -c Release -o /app/build --no-restore

# ---- Етап 2: публікація
FROM build AS publish
RUN dotnet publish "Platform.ApiGateway.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- Етап 3: фінальний образ aspnet (слухає 8080)
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Platform.ApiGateway.dll"]
