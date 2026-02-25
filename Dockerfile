# ---------- BUILD ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copia tudo
COPY . .

# Restaura dependências
RUN dotnet restore

# Publica
RUN dotnet publish -c Release -o /app/publish

# ---------- RUNTIME ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Render usa a variável PORT
ENV ASPNETCORE_URLS=http://0.0.0.0:${PORT}

# Copia o build
COPY --from=build /app/publish .

# ⚠️ CONFIRA O NOME DO DLL
# Se seu projeto for SimpleChat.csproj → SimpleChat.dll
CMD ["dotnet", "SimpleChat.dll"]
