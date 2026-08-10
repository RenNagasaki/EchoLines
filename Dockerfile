# Build stage
#
# ⚠ The SDK is PINNED, and the pin is load-bearing. The floating `sdk:10.0` tag moved on to 10.0.3xx,
# which produced a publish output with no Blazor framework assets at all: no wwwroot/_framework, and
# not one _framework route in the static-web-assets manifest either (10 endpoints instead of 30).
# The admin UI then rendered perfectly and reacted to nothing, because /_framework/blazor.web.js
# answered 404 and no circuit ever started. Same source, same commands — only the SDK differed.
# Before raising this pin, build it and check the assertion below still passes.
FROM mcr.microsoft.com/dotnet/sdk:10.0.101 AS build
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

# TEMPORARY DIAGNOSTIC. The same SDK version produces the Blazor assets on Windows and in WSL Linux,
# but not here, so the difference is in this image rather than in the source or the commands. This
# prints what it actually has to work with. Remove once the cause is known.
RUN echo "=== aspnetcore runtime ===" && dotnet --list-runtimes | grep -i aspnet \
    ; echo "=== is the internal assets package restored? (blazor.web.js lives in it, not in the SDK) ===" \
    ; ls -d /root/.nuget/packages/microsoft.aspnetcore.app.internal.assets/* 2>/dev/null || echo "  NOT RESTORED" \
    ; echo "=== blazor.web.js anywhere in the nuget cache ===" \
    ; find /root/.nuget/packages -name 'blazor.web.js' 2>/dev/null | head -3 \
    ; echo "=== published wwwroot ===" ; find /app/wwwroot -type f 2>/dev/null \
    ; true

# Fail the build rather than ship an admin UI that renders and does nothing. Everything in it — the
# checkboxes, the release buttons, the filters — runs over the Blazor circuit, and the circuit cannot
# start without this file. Its absence is invisible from the outside: the pages still look right.
RUN test -s /app/wwwroot/_framework/blazor.web.js \
    || (echo "FATAL: blazor.web.js missing from the publish output — the admin UI would be inert. See the SDK pin above." >&2 && exit 1)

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
