# Лаб. 10: багатоетапний Dockerfile catalog-api (Catalog.Api у дереві структури = CatalogService.Api).
# Збирати з кореня репозиторію:
#   docker build -t catalog-api:v1 -f Services/Catalog/CatalogService.Api/Dockerfile .
# Образ SDK (~800 МБ) лише компілює; у фінальний образ aspnet (~200 МБ) копіюється тільки результат публікації.
# Налаштування — змінні оточення з ConfigMap / Secret (deploy/k8s): ConnectionStrings__CatalogDb, Jwt__SecretKey,
# Kestrel__Endpoints__http__Url (REST, 8080) і Kestrel__Endpoints__grpc__Url (gRPC, 8081).

# ---- Етап 1: збірка. Спершу лише *.csproj → restore: цей шар кешується і не перезбирається, поки не змінились залежності
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["Directory.Build.props", "./"]
COPY ["Platform.ServiceDefaults/Platform.ServiceDefaults.csproj", "Platform.ServiceDefaults/"]
COPY ["Platform.EventBus/Platform.EventBus.csproj", "Platform.EventBus/"]
COPY ["Services/Catalog/CatalogService.Domain/CatalogService.Domain.csproj", "Services/Catalog/CatalogService.Domain/"]
COPY ["Services/Catalog/CatalogService.Dal/CatalogService.Dal.csproj", "Services/Catalog/CatalogService.Dal/"]
COPY ["Services/Catalog/CatalogService.Bll/CatalogService.Bll.csproj", "Services/Catalog/CatalogService.Bll/"]
COPY ["Services/Catalog/CatalogService.Api/CatalogService.Api.csproj", "Services/Catalog/CatalogService.Api/"]
RUN dotnet restore "Services/Catalog/CatalogService.Api/CatalogService.Api.csproj"
# лише потрібні каталоги (а не COPY . .): зміни в інших сервісах не інвалідують кеш цього образу
COPY ["Platform.ServiceDefaults/", "Platform.ServiceDefaults/"]
COPY ["Platform.EventBus/", "Platform.EventBus/"]
COPY ["Services/Catalog/", "Services/Catalog/"]
WORKDIR "/src/Services/Catalog/CatalogService.Api"
RUN dotnet build "CatalogService.Api.csproj" -c Release -o /app/build --no-restore

# ---- Етап 2: публікація
FROM build AS publish
RUN dotnet publish "CatalogService.Api.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- Етап 3: фінальний образ — лише runtime ASP.NET Core
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
EXPOSE 8081
USER $APP_UID
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "CatalogService.Api.dll"]
