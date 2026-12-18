FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Eyadty_API.csproj ./
RUN dotnet restore Eyadty_API.csproj
COPY . ./
RUN dotnet publish Eyadty_API.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=10000
ENV TZ=Asia/Amman
COPY --from=build /app/publish ./
USER $APP_UID
EXPOSE 10000
ENTRYPOINT ["dotnet", "Eyadty_API.dll"]
