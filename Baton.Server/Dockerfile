# DLL은 CPU 종류와 관계없으므로 이미지를 만드는 PC에서 한 번만 빌드한다.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY Directory.Build.props global.json ./
COPY Baton.Server/Baton.Server.csproj Baton.Server/
RUN dotnet restore Baton.Server/Baton.Server.csproj
COPY Baton/Core/ Baton/Core/
COPY Baton.Server/ Baton.Server/
RUN dotnet publish Baton.Server/Baton.Server.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/runtime:10.0
RUN apt-get update && apt-get install -y --no-install-recommends libsqlite3-0 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /publish/ ./
COPY LICENSE Docs/ThirdPartyNotices.md ./
# /workspace에는 티켓 DB와 첨부가, /settings에는 서버 인증서와 접속 키, DB 연결 정보가 남는다. 둘 다 볼륨으로 연결한다.
RUN mkdir -p /workspace /settings && chown $APP_UID:$APP_UID /workspace /settings && chmod 700 /workspace /settings
ENV XDG_DATA_HOME=/settings
EXPOSE 7070
USER $APP_UID
ENTRYPOINT ["dotnet", "Baton.Server.dll", "/workspace"]
CMD ["7070"]
