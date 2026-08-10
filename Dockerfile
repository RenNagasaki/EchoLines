# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# NuGet.config comes first and on its own: <redacted> has a private company feed configured
# globally that answers 401. The file clears the source list down to nuget.org, and restore fails
# without it.
COPY NuGet.config ./
COPY Echolines.sln ./
COPY Echolines.Server/Echolines.Server.csproj Echolines.Server/
COPY Echolines.Tests/Echolines.Tests.csproj Echolines.Tests/
RUN dotnet restore Echolines.Server/Echolines.Server.csproj

COPY . .
RUN dotnet publish Echolines.Server/Echolines.Server.csproj -c Release -o /app --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./

# Non-root: the service takes anonymous writes from the open internet by design, so it should not be
# root in its own container as well.
USER $APP_UID

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Echolines.Server.dll"]
