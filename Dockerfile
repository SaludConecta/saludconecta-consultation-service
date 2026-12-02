FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SaludConecta.Consultation.sln ./
COPY src/SaludConecta.Consultation.Domain/SaludConecta.Consultation.Domain.csproj src/SaludConecta.Consultation.Domain/
COPY src/SaludConecta.Consultation.Application/SaludConecta.Consultation.Application.csproj src/SaludConecta.Consultation.Application/
COPY src/SaludConecta.Consultation.Infrastructure/SaludConecta.Consultation.Infrastructure.csproj src/SaludConecta.Consultation.Infrastructure/
COPY src/SaludConecta.Consultation.Interfaces/SaludConecta.Consultation.Interfaces.csproj src/SaludConecta.Consultation.Interfaces/

RUN dotnet restore src/SaludConecta.Consultation.Interfaces/SaludConecta.Consultation.Interfaces.csproj

COPY src/ src/
RUN dotnet publish src/SaludConecta.Consultation.Interfaces/SaludConecta.Consultation.Interfaces.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "SaludConecta.Consultation.Interfaces.dll"]
