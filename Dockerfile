FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Sample.Knowledge/src/ ./Sample.Knowledge/src/
RUN dotnet restore Sample.Knowledge/src/Sample.Knowledge --locked-mode
RUN dotnet publish Sample.Knowledge/src/Sample.Knowledge -c Release --no-restore -o /out -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
COPY --from=build /out/ ./
COPY sample文件/ /knowledge/
ENV SHOP_DOCS=/knowledge SHOP_CONTAINER=true
USER $APP_UID
EXPOSE 6254
ENTRYPOINT ["dotnet", "Sample.Knowledge.dll"]
