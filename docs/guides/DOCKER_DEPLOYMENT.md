# Docker Deployment Guide (Private Registry + Ubuntu)

This project uses the **.NET SDK built-in container publishing** (`dotnet publish /t:PublishContainer`) to build and push a ready-to-run Linux container image directly to the private registry (`<your-registry>`), without needing a `Dockerfile` or `docker-compose.yml`.

## Prerequisites

- **Build machine (macOS / Windows / Linux):**
  - .NET 10+ SDK installed
  - Docker CLI (only needed for `docker login` to store registry credentials in `~/.docker/config.json`)
- **Target server (Ubuntu):**
  - Docker Engine installed

---

## 1. Log in to the Private Registry (Build Machine)

```bash
docker login <your-registry>
```

---

## 2. Build and Push the Container Image

Run from the repository root (`github/`):

### Standard Ubuntu (`x86_64` / `linux-x64`)

```bash
dotnet publish source/NitkKaraoke/NitkKaraoke.csproj \
  -c Release \
  -r linux-x64 \
  /t:PublishContainer \
  -p:ContainerRegistry=<your-registry> \
  -p:ContainerRepository=nitk-karaoke \
  -p:ContainerImageTag=latest
```

### ARM64 Ubuntu (`linux-arm64`, e.g., AWS Graviton / Oracle Ampere)

Replace `-r linux-x64` with `-r linux-arm64`.

> **Tip:** Replace `latest` with a version tag (e.g., `1.0.0`) for versioned releases.

---

## 3. Deploy on Ubuntu Server

1. Log in to the private registry on the Ubuntu server (first time only):

   ```bash
   docker login <your-registry>
   ```

2. Pull the latest image:

   ```bash
   docker pull <your-registry>/nitk-karaoke:latest
   ```

3. Stop and remove any existing container (if updating):

   ```bash
   docker stop nitk-karaoke && docker rm nitk-karaoke
   ```

4. Run the container:

   ```bash
   docker run -d \
     --name nitk-karaoke \
     --restart unless-stopped \
     -p 8080:8080 \
     -e ASPNETCORE_ENVIRONMENT=Production \
     -e ASPNETCORE_URLS=http://+:8080 \
     -v nitk_app_data:/app/App_Data \
     <your-registry>/nitk-karaoke:latest
   ```

### Optional Environment Variables

Pass these with `-e` if needed:

| Variable | Description |
| --- | --- |
| `YouTube__ApiKeys__0` | YouTube Data API v3 key |
| `Redis__ConnectionString` | Redis connection string (if using external Redis) |

---

## 4. Verify Running Container

```bash
docker ps
curl -fsS http://localhost:8080/health
```
