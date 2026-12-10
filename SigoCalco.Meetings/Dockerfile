FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["SigoCalco.Meetings/01.Meetings.Api/Meetings.Api/Meetings.Api.csproj", "SigoCalco.Meetings/01.Meetings.Api/Meetings.Api/"]
COPY ["SigoCalco.Meetings/02.Meetings.Application/Meetings.Application/Meetings.Application.csproj", "SigoCalco.Meetings/02.Meetings.Application/Meetings.Application/"]
COPY ["SigoCalco.Meetings/03.Meetings.Domain/Meetings.Domain/Meetings.Domain.csproj", "SigoCalco.Meetings/03.Meetings.Domain/Meetings.Domain/"]
COPY ["SigoCalco.Meetings/04.Meetings.Infrastructure/Meetings.Infrastructure.Persistence/Meetings.Infrastructure.Persistence.csproj", "SigoCalco.Meetings/04.Meetings.Infrastructure/Meetings.Infrastructure.Persistence/"]

RUN dotnet restore "SigoCalco.Meetings/01.Meetings.Api/Meetings.Api/Meetings.Api.csproj"

COPY . .

RUN dotnet publish "SigoCalco.Meetings/01.Meetings.Api/Meetings.Api/Meetings.Api.csproj" \
    -c Release -o /out --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /out/ .

USER $APP_UID

ENTRYPOINT ["dotnet", "Meetings.Api.dll"]