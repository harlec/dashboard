FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY SmtpReceptor.csproj ./
RUN dotnet restore ./SmtpReceptor.csproj
COPY . ./
RUN dotnet publish ./SmtpReceptor.csproj -c Release -o /publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /publish .
# Carpeta del certificado autofirmado (volumen), propiedad del usuario sin privilegios "app" de la imagen
RUN mkdir -p /data && chown app:app /data
USER app
# Puertos altos dentro del contenedor (un usuario sin privilegios no puede abrir 465/587); el compose los publica como 465/587
ENV SMTP_PUERTO_SSL=2465 SMTP_PUERTO_STARTTLS=2587 SMTP_DATOS=/data
EXPOSE 2465 2587
ENTRYPOINT ["dotnet", "SmtpReceptor.dll"]
