FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/FinancialLedger.Api/FinancialLedger.Api.csproj src/FinancialLedger.Api/
RUN dotnet restore src/FinancialLedger.Api/FinancialLedger.Api.csproj
COPY src/FinancialLedger.Api/ src/FinancialLedger.Api/
WORKDIR /src/src/FinancialLedger.Api
RUN dotnet publish FinancialLedger.Api.csproj --configuration Release --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FinancialLedger.Api.dll"]
