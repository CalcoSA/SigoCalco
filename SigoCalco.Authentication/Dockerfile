FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["SigoCalco.Authentication/01.Authentication.Api/Authentication.Api/Authentication.Api.csproj", "SigoCalco.Authentication/01.Authentication.Api/Authentication.Api/"]
COPY ["SigoCalco.Authentication/02.Authentication.Application/Authentication.Application/Authentication.Application.csproj", "SigoCalco.Authentication/02.Authentication.Application/Authentication.Application/"]
COPY ["SigoCalco.Authentication/03.Authentication.Domain/Authentication.Domain/Authentication.Domain.csproj", "SigoCalco.Authentication/03.Authentication.Domain/Authentication.Domain/"]
COPY ["SigoCalco.Authentication/04.Authentication.Infrastructure/Authentication.Infrastructure.Persistence/Authentication.Infrastructure.Persistence.csproj", "SigoCalco.Authentication/04.Authentication.Infrastructure/Authentication.Infrastructure.Persistence/"]

RUN dotnet restore "SigoCalco.Authentication/01.Authentication.Api/Authentication.Api/Authentication.Api.csproj"

COPY . .

RUN dotnet publish "SigoCalco.Authentication/01.Authentication.Api/Authentication.Api/Authentication.Api.csproj" \
    -c Release -o /out --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /out/ .

USER $APP_UID

ENTRYPOINT ["dotnet", "SigoCalco.Authentication.Api.dll"]