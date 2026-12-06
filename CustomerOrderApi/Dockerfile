# =============================================================================
#  Лабораторная работа № 10. Многоступенчатая сборка ASP.NET Core приложения.
# -----------------------------------------------------------------------------
#  Этап 1 (build)  — образ SDK: восстановление зависимостей и публикация.
#  Этап 2 (final)  — облегчённый runtime-образ только с ASP.NET Core Runtime.
#
#  Сборка:  docker build -t customerorderapi:latest -f CustomerOrderApi/Dockerfile .
#  Запуск:  docker compose up --build
# =============================================================================

# ---------- Этап сборки ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Сначала копируем только файлы проектов — слой restore кэшируется
# и не пересобирается при изменении исходного кода.
COPY Directory.Build.props ./
COPY CustomerOrderApi/CustomerOrderApi.csproj CustomerOrderApi/
RUN dotnet restore CustomerOrderApi/CustomerOrderApi.csproj

# Затем копируем весь исходный код и публикуем приложение.
COPY CustomerOrderApi/ CustomerOrderApi/
WORKDIR /src/CustomerOrderApi
RUN dotnet publish CustomerOrderApi.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---------- Этап запуска ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Приложение слушает порт 8080 (стандартный порт ASP.NET Core 8 в контейнере).
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ASPNETCORE_ENVIRONMENT=Production

# === Безопасность (ЛР № 10): приложение работает от непривилегированного пользователя ===
RUN useradd --uid 10001 --user-group --no-log-init --create-home --shell /bin/false appuser \
    && chown -R appuser:appuser /app

COPY --from=build --chown=appuser:appuser /app/publish .

# В образе aspnet:8.0 нет wget/curl, поэтому HEALTHCHECK не задаём;
# проверка работоспособности выполняется через docker compose / внешние средства.
USER appuser

EXPOSE 8080

ENTRYPOINT ["dotnet", "CustomerOrderApi.dll"]
