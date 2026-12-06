# Лабораторная работа № 10

**Тема:** Docker-контейнеризация ASP.NET Core приложения. Сборка и запуск через Docker Compose.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Установить Docker и Docker Compose.
2. Создать `.dockerignore`, `Dockerfile` (многоступенчатая сборка), `.env`,
   `docker-compose.yml`.
3. Собрать образ приложения и запустить его вместе с SQL Server.
4. Проверить работу API и сохранность данных в томе.
5. Опубликовать образ в Docker Hub и запустить на другой машине.
6. Рассмотреть рекомендации по безопасности контейнеров.

## 2. Установка Docker

**Windows/macOS:** Docker Desktop с <https://www.docker.com/get-started>
(на Windows при необходимости включить WSL 2 backend).

**Ubuntu:**

```bash
sudo apt update
sudo apt install docker.io docker-compose -y
sudo systemctl enable docker
sudo systemctl start docker

docker --version
docker compose version
```

## 3. Файлы конфигурации

### 3.1. `.dockerignore`

Исключает из контекста сборки служебные и лишние файлы — образ собирается
быстрее, а в него не попадают тесты и локальные настройки:

```
**/.dockerignore
**/.env
**/.git
**/.vs
**/.vscode
**/bin
**/obj
**/artifacts
**/publish
**/docker-compose*.yml
**/Dockerfile*
**/*.db
**/CustomerOrderApi.Tests
**/HelloApp
**/ProductApi
```

### 3.2. `CustomerOrderApi/Dockerfile`

Многоступенчатая сборка: SDK для компиляции → runtime-образ только с
ASP.NET Core Runtime.

```dockerfile
# ---------- Этап сборки ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY CustomerOrderApi/CustomerOrderApi.csproj CustomerOrderApi/
RUN dotnet restore CustomerOrderApi/CustomerOrderApi.csproj

COPY CustomerOrderApi/ CustomerOrderApi/
WORKDIR /src/CustomerOrderApi
RUN dotnet publish CustomerOrderApi.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---------- Этап запуска ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ASPNETCORE_ENVIRONMENT=Production

# Безопасность: приложение работает от непривилегированного пользователя
RUN useradd --uid 10001 --user-group --no-log-init --create-home --shell /bin/false appuser \
    && chown -R appuser:appuser /app

COPY --from=build --chown=appuser:appuser /app/publish .

USER appuser
EXPOSE 8080
ENTRYPOINT ["dotnet", "CustomerOrderApi.dll"]
```

Почему так:

* сначала копируются только `.csproj` и `Directory.Build.props` → слой
  `dotnet restore` кэшируется и не пересобирается при изменении кода;
* `UseAppHost=false` — не нужен native-хост, достаточно `dotnet app.dll`;
* итоговый образ базируется на `aspnet` (без SDK), весит существенно меньше;
* приложение не работает от `root`.

### 3.3. `.env.example`

```dotenv
ACCEPT_EULA=Y
SA_PASSWORD=YourStrong!Passw0rd
SQL_PORT=1433
DATABASE=CustomerOrderDb
API_PORT=5000

JWT_KEY=SuperSecretKeyForDevDontUseInProd12345
JWT_ISSUER=CustomerOrderApi
JWT_AUDIENCE=CustomerOrderApiClients

ADMIN_EMAIL=admin@example.com
ADMIN_PASSWORD=Admin123!
CURRENCY_REFRESH_SECONDS=300
```

Скопируйте в `.env` (`cp .env.example .env`) — файл исключён из Git.

### 3.4. `docker-compose.yml`

```yaml
services:

  sqlserver:
    image: mcr.microsoft.com/mssql/server:2022-latest
    container_name: customerorder-sqlserver
    environment:
      ACCEPT_EULA: ${ACCEPT_EULA:-Y}
      MSSQL_SA_PASSWORD: ${SA_PASSWORD:-YourStrong!Passw0rd}
      MSSQL_PID: Developer
    ports:
      # БД доступна только на localhost
      - "127.0.0.1:${SQL_PORT:-1433}:1433"
    volumes:
      - sqlserver-data:/var/opt/mssql     # данные сохраняются между перезапусками
    networks: [app-network]
    healthcheck:
      test: ["CMD-SHELL", "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$MSSQL_SA_PASSWORD\" -C -Q 'SELECT 1' || exit 1"]
      interval: 10s
      timeout: 5s
      retries: 10
      start_period: 30s
    restart: unless-stopped

  api:
    build:
      context: .
      dockerfile: CustomerOrderApi/Dockerfile
    container_name: customerorder-api
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ASPNETCORE_URLS: http://+:8080
      # Переменные окружения переопределяют appsettings.json
      ConnectionStrings__DefaultConnection: "Server=sqlserver;Database=${DATABASE:-CustomerOrderDb};User Id=sa;Password=${SA_PASSWORD:-YourStrong!Passw0rd};TrustServerCertificate=True;Encrypt=False"
      Jwt__Key: ${JWT_KEY:-SuperSecretKeyForDevDontUseInProd12345}
      Jwt__Issuer: ${JWT_ISSUER:-CustomerOrderApi}
      Jwt__Audience: ${JWT_AUDIENCE:-CustomerOrderApiClients}
      Admin__Email: ${ADMIN_EMAIL:-admin@example.com}
      Admin__Password: ${ADMIN_PASSWORD:-Admin123!}
      Currency__RefreshIntervalSeconds: ${CURRENCY_REFRESH_SECONDS:-300}
    ports:
      - "${API_PORT:-5000}:8080"
    depends_on:
      sqlserver:
        condition: service_healthy
    networks: [app-network]
    restart: unless-stopped

networks:
  app-network:
    driver: bridge

volumes:
  sqlserver-data:
```

Обратите внимание на двойное подчёркивание: `ConnectionStrings__DefaultConnection`
в контейнере читается как `ConnectionStrings:DefaultConnection` — так
переопределяются вложенные настройки `appsettings.json`.

Если нужно подключаться не к контейнерному SQL Server, а к локальному на
Windows, в строке подключения используйте `host.docker.internal` и убедитесь,
что в SQL Server Configuration Manager включён TCP/IP на порту 1433.

## 4. Сборка и запуск

```bash
cp .env.example .env
docker compose up --build
```

Порядок запуска:

1. контейнер `sqlserver` стартует и проходит healthcheck;
2. собирается образ API;
3. API стартует и `DatabaseMigrationService` применяет миграции;
4. создаются роли и администратор.

Проверка:

```bash
docker compose ps                       # оба сервиса Up (healthy)
docker compose logs -f api              # логи миграций и фонового сервиса

curl http://localhost:5000/status
curl http://localhost:5000/health
curl http://localhost:5000/api/customers
```

* Swagger: <http://localhost:5000/swagger>
* Чат: <http://localhost:5000/chat.html>

## 5. Проверка сохранности данных (том)

```bash
# 1. Создаём клиента
curl -X POST http://localhost:5000/api/customers \
     -H "Content-Type: application/json" \
     -d '{"name":"Docker Тестов","email":"docker@example.com"}'

# 2. Перезапускаем контейнеры без удаления тома
docker compose down
docker compose up -d

# 3. Клиент на месте
curl http://localhost:5000/api/customers
```

`docker compose down -v` удалит том `sqlserver-data` и все данные.

## 6. Публикация в Docker Hub

```bash
docker login
docker images                                   # найти customerorder-api

docker tag customerorder-api:latest <username>/customerorderapi:latest
docker push <username>/customerorderapi:latest
```

Запуск на другой машине:

```bash
docker pull <username>/customerorderapi:latest
docker run -d -p 5000:8080 \
  -e ConnectionStrings__DefaultConnection="Server=...;Database=CustomerOrderDb;..." \
  -e Jwt__Key="..." \
  <username>/customerorderapi:latest
```

## 7. Рекомендации по безопасности контейнеров

1. **Не запускать от root** — в Dockerfile создан пользователь `appuser`.
2. **Минимальный базовый образ** — `aspnet:8.0` вместо `sdk`; при
   необходимости — `-alpine` или distroless.
3. **Секреты — не в образе** — только через `.env`/Docker secrets/переменные
   окружения; `.env` и `appsettings.Local.json` в `.gitignore`.
4. **Не публиковать БД наружу** — порт SQL Server привязан к `127.0.0.1`.
5. **Healthcheck и `depends_on: condition: service_healthy`** — корректный
   порядок старта без «падающих» контейнеров.
6. **Read-only файловая система** — `read_only: true` + `tmpfs: [/tmp]`,
   если приложению не нужна запись.
7. **Ограничение ресурсов** — `deploy.resources.limits` / `mem_limit`, `cpus`.
8. **Сканирование образов** — `docker scout cves`, регулярное обновление
   базовых образов.
9. **`restart: unless-stopped`** и логирование в stdout — интеграция с
   Docker/Kubernetes.
10. **Короткоживущие JWT и HTTPS** — терминация TLS на reverse proxy
    (nginx/traefik) перед API.

## 8. Выводы

Docker позволяет упаковать ASP.NET Core приложение вместе со всеми
зависимостями и запускать его одинаково на любой машине с Docker Engine.
Многоступенчатая сборка уменьшает размер образа, именованный том сохраняет
данные БД между перезапусками, а Docker Compose описывает связку «API + SQL
Server» одним файлом. Соблюдение рекомендаций по безопасности (непривилегированный
пользователь, секреты вне образа, закрытые порты) делает контейнерное
развёртывание пригодным не только для разработки, но и для эксплуатации.
