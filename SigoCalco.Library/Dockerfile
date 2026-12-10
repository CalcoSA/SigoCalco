FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["SigoCalco.Library/Library.Api/Library.Api.csproj", "SigoCalco.Library/Library.Api/"]
COPY ["SigoCalco.Library/Library.Application/Library.Application.csproj", "SigoCalco.Library/Library.Application/"]
COPY ["SigoCalco.Library/Library.Domain/Library.Domain.csproj", "SigoCalco.Library/Library.Domain/"]
COPY ["SigoCalco.Library/Library.Infrastructure.Persistance/Library.Infrastructure.Persistance.csproj", "SigoCalco.Library/Library.Infrastructure.Persistance/"]

RUN dotnet restore "SigoCalco.Library/Library.Api/Library.Api.csproj"

COPY . .

RUN dotnet publish "SigoCalco.Library/Library.Api/Library.Api.csproj" \
    -c Release -o /out --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /out/ .

USER $APP_UID

ENTRYPOINT ["dotnet", "Library.Api.dll"]