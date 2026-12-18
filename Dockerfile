FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

COPY *.sln ./
COPY Directory.Build.props ./
COPY src/IplStore.Domain/*.csproj src/IplStore.Domain/
COPY src/IplStore.Application/*.csproj src/IplStore.Application/
COPY src/IplStore.Infrastructure/*.csproj src/IplStore.Infrastructure/
COPY src/IplStore.Api/*.csproj src/IplStore.Api/
RUN dotnet restore src/IplStore.Api/IplStore.Api.csproj

COPY src/ src/
RUN dotnet publish src/IplStore.Api -c Release -o /out

FROM mcr.microsoft.com/dotnet/sdk:10.0
WORKDIR /app
COPY --from=build /out .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Development
ENTRYPOINT ["dotnet", "IplStore.Api.dll"]