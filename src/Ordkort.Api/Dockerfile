# SDK 只在构建阶段使用；先复制项目文件以复用依赖缓存。
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /source
COPY global.json ./
COPY src/Ordkort.Api/Ordkort.Api.csproj src/Ordkort.Api/
RUN dotnet restore src/Ordkort.Api/Ordkort.Api.csproj
COPY src/Ordkort.Api/ src/Ordkort.Api/
RUN dotnet publish src/Ordkort.Api/Ordkort.Api.csproj -c Release --no-restore -o /publish /p:UseAppHost=false

# 运行镜像只包含 ASP.NET 运行时和发布文件，包括动词表。
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS final
WORKDIR /app
COPY --from=build /publish ./
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Ordkort.Api.dll"]
