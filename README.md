# NNPRO E-Learning System

E-learningová platforma postavená na **ASP.NET Core (.NET 10)**, **Vue.js (SPA)**, **MariaDB**, **Redis** a reverzní
proxy **Caddy** běžící v Dockeru.

## 1. Architektura a přehled prostředí

Projekt využívá sdílený základ **`docker-compose.base.yaml`**, ze kterého pomocí klíče `extends` dědí jednotlivé
spustitelné konfigurace podle účelu použití:

| Soubor                             | Účel                                                                             | Spuštěné služby                                               |
|:-----------------------------------|:---------------------------------------------------------------------------------|:--------------------------------------------------------------|
| `docker-compose.dev.backend.yaml`  | Lokální vývoj backendu v IDE (pouze DB + Redis v Dockeru)                        | `db`, `redis`                                                 |
| `docker-compose.dev.frontend.yaml` | Lokální vývoj frontendu (`npm run dev` na `:5173`, celý backend stack v Dockeru) | `db`, `redis`, `backend` (Development, HTTP `:8080`)          |
| `docker-compose.yaml`              | Kompletní vývojový stack v Dockeru včetně HTTPS proxy                            | `caddy`, `frontend`, `backend` (Development), `db`, `redis`   |
| `docker-compose.prod.yaml`         | Ostré produkční nasazení na Linux serveru                                        | `caddy`, `frontend`, `backend` (2× Production), `db`, `redis` |

> **Poznámka k `docker-compose.base.yaml`:** Základní soubor definuje společné parametry služeb (image, healthchecky,
> interní síť `app_net`, připojení `dp_keys` a výchozí proměnné prostředí). Nespouští se samostatně — jednotlivá
> prostředí
> z něj dědí a doplňují pouze své rozdíly (mapování portů, počet replik, `target` buildu, `depends_on` a deklarace
> volumes).

### Síťová architektura a TLS

* **Jediný vstupní bod (Caddy):** V konfiguracích `docker-compose.yaml` a `docker-compose.prod.yaml` vystavuje porty
  `80/tcp`, `443/tcp` a `443/udp` reverzní proxy **Caddy**. V produkci automaticky získává a obnovuje certifikáty od
  **Let's Encrypt**; při lokálním spuštění (`DOMAIN=localhost`) si automaticky generuje vlastní lokální certifikát přes
  interní CA.
* **Interní komunikace po HTTP:** Uvnitř privátní Docker sítě `app_net` komunikují služby čistě po HTTP (backend na
  portu `8080`); TLS certifikát pro Kestrel není potřeba. Backend v Dockeru používá samostatný PFX certifikát pro
  šifrování Data Protection klíčů. Hostitelské cesty k PFX a souboru s heslem se nastavují v `.env` proměnnými
  `DATA_PROTECTION_CERT_HOSTPATH` a `DATA_PROTECTION_CERT_PASSWORD_HOSTPATH`; uvnitř kontejneru jsou soubory připojené
  na pevně dané container paths.
* **Load balancing:** V `docker-compose.prod.yaml` Caddy rozkládá požadavky na `/api/*` (**round-robin**) mezi **2
  repliky backendu**, zatímco ostatní cesty (`/*`) směruje na **Nginx** kontejner s Vue.js aplikací.

## 2. Prerekvizity a konfigurace prostředí

Všechny Docker příkazy spouštěj z kořene repozitáře. Před prvním spuštěním vytvoř konfigurační soubor `.env` ze sdílené
šablony (používá se jak pro lokální vývoj, tak pro produkci):

```bash
cp .env.example .env
```

> **Poznámka k `.env`:** Docker Compose umí interpolovat proměnné, ale databázové připojovací řetězce se automaticky
> nesynchronizují s `DB_PASSWORD`. Při změně hesla proto aktualizuj i `DOCKER_DB_CONNECTION_STRING` a
> `ConnectionStrings__DefaultConnection`. Pro produkci nastav vlastní náhodný `JwtOptions__SecretKey` dlouhý alespoň 64
> znaků; výchozí hodnoty v `.env.example` jsou pouze pro vývoj.

* **Vývoj v Dockeru:** Kestrel certifikát nepotřebuje; lokální HTTPS prohlížeče zajišťuje Caddy. Každá Compose
  konfigurace, která spouští backend, vyžaduje PFX certifikát, soubor s heslem a jejich hostitelské cesty v kořenovém
  `.env` (`DATA_PROTECTION_CERT_HOSTPATH` a `DATA_PROTECTION_CERT_PASSWORD_HOSTPATH`; při lokálním vývoji soubory v
  `.secrets`). Obě proměnné jsou povinné — bez nich Compose skončí chybou. Compose připojí soubory do kontejneru jako
  secrets.
* **Vývoj přímo na hostiteli (mimo Docker):** Také lokální backend vyžaduje konfiguraci Data Protection (adresář klíčů,
  PFX a soubor s heslem) v kořenovém `.env`; bez ní při startu skončí chybou. Relativní cesty se vyhodnocují vůči
  umístění `.env`, takže fungují i při spuštění z IDE s pracovním adresářem `Backend`. Frontend běží lokálně přes HTTP
  (`http://localhost:5173`), backend z IDE na `http://localhost:8080`. Kořenový `.env` obsahuje proměnné pro Docker i
  lokální připojení backendu k databázi a Redis na `localhost`. Pro frontend zadej:
  ```bash
  cd frontend
  cp .env.example .env
  npm install
  npm run dev
  ```
  Výchozí `VITE_API_URL` v `frontend/.env.example` míří na `http://localhost:8080/api`; backend spusť z IDE nebo přes
  `docker-compose.dev.frontend.yaml`. Potřebuješ Node.js 24.12+ nebo 22.18+ a npm. Vývojový profil backendu povoluje
  CORS pro Vite (`http://localhost:5173`, `https://localhost:5173`) i lokální Caddy (`https://localhost`). Certifikát
  není potřeba, pokud backend spouštíš přes HTTP; pro HTTPS profil Kestrelu:
  ```bash
  dotnet dev-certs https --trust
  ```
* **Data Protection certifikát pro Windows a vývojový Docker:** `dotnet dev-certs https --trust` řeší pouze HTTPS pro
  Kestrel, ne ochranu Data Protection klíčů. Z kořene repozitáře spusť v PowerShellu následující příkazy pro vytvoření
  lokálního PFX a souboru s heslem:
  ```powershell
  $secretDir = Join-Path $env:USERPROFILE "nnpro-secrets"
  $composeSecretDir = Join-Path (Get-Location) ".secrets"
  $keyDir = Join-Path $composeSecretDir "dataprotectionkeys"
  New-Item -ItemType Directory -Force $secretDir, $composeSecretDir, $keyDir | Out-Null

  $randomBytes = New-Object byte[] 48
  $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
  $rng.GetBytes($randomBytes)
  $password = [Convert]::ToBase64String($randomBytes)
  $rng.Dispose()

  $passwordPath = Join-Path $secretDir "dataprotectionpassword"
  Set-Content -Path $passwordPath -Value $password -NoNewline

  $securePassword = ConvertTo-SecureString $password -AsPlainText -Force
  $certificate = New-SelfSignedCertificate `
    -Subject "CN=NNPRO Data Protection" `
  -CertStoreLocation "Cert:\CurrentUser\My" `
  -KeyAlgorithm RSA -KeyLength 3072 -KeyExportPolicy Exportable `
  -NotAfter (Get-Date).AddYears(10)

  $pfxPath = Join-Path $secretDir "dataprotection.pfx"
  Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $securePassword | Out-Null

  Copy-Item $pfxPath (Join-Path $composeSecretDir "dataprotection.pfx") -Force
  Copy-Item $passwordPath (Join-Path $composeSecretDir "dataprotectionpassword") -Force
  ```
  Backend načítá `DATA_PROTECTION_KEY_DIRECTORY`, `DATA_PROTECTION_CERT_HOSTPATH` a
  `DATA_PROTECTION_CERT_PASSWORD_HOSTPATH` z kořenového `.env`. Výchozí cesty v `.env.example` míří do `.secrets` a
  odpovídají souborům vytvořeným výše; není potřeba nastavovat uživatelské proměnné prostředí ani upravovat
  `appsettings.Development.json`. Ujisti se, že cílové cesty jsou soubory, ne adresáře.
  Potom spusť příslušný stack z kořene repozitáře (`docker compose up -d --build` nebo
  `docker compose -f docker-compose.dev.frontend.yaml up -d --build`). Proměnné `DATA_PROTECTION_*_HOSTPATH` v `.env`
  označují cesty na hostiteli; Compose je připojí jako secrets `data_protection_pfx` a `data_protection_password` na
  pevných cestách `/run/secrets/data_protection_pfx` a `/run/secrets/data_protection_password`. Vedle
  `DataProtection__KeyDirectory` jsou v Compose nastavené cílové runtime cesty `DataProtection__CertificatePath` a
  `DataProtection__CertificatePasswordFile` pod `/home/app/dppfx`. Startovací skript zkopíruje secrets do tohoto
  adresáře, nastaví přístup pouze pro UID `1654` a poté spustí backend jako neprivilegovaný uživatel. Backend ukládá
  klíče do volume `dp_keys` na `/home/app/dp_keys`; ověř vytvoření XML klíče příkazem
  `docker compose exec backend ls -la /home/app/dp_keys` (nebo s `-f docker-compose.dev.frontend.yaml` pro frontendový
  vývojový stack). Složky `.secrets` i `nnpro-secrets` obsahují privátní klíč nebo heslo — nesdílej je ani necommituj.

* **Data Protection certifikát pro Linux:** Z kořene repozitáře vytvoř certifikát a heslo; v kořenovém `.env` nastav
  jejich cesty pro Docker Compose i backend spuštěný přímo na hostiteli:
  ```bash
  umask 077
  secret_dir="$HOME/.config/nnpro/secrets"
  mkdir -p "$secret_dir" .secrets/dataprotectionkeys

  openssl req -x509 -newkey rsa:3072 -sha256 -nodes -days 3650 \
  -keyout "$secret_dir/dataprotection-key.pem" \
  -out "$secret_dir/dataprotection-cert.pem" \
  -subj "/CN=NNPRO Data Protection"
  openssl rand -base64 48 | tr -d '\n' > "$secret_dir/dataprotectionpassword"
  openssl pkcs12 -export \
  -out "$secret_dir/dataprotection.pfx" \
  -inkey "$secret_dir/dataprotection-key.pem" \
  -in "$secret_dir/dataprotection-cert.pem" \
  -passout "file:$secret_dir/dataprotectionpassword"

  cp "$secret_dir/dataprotection.pfx" .secrets/dataprotection.pfx
  cp "$secret_dir/dataprotectionpassword" .secrets/dataprotectionpassword
  ```

## 3. Spuštění jednotlivých prostředí

> **Poznámka:** Při přepínání mezi různými režimy vždy nejprve ukonči předchozí stack (`docker compose down` nebo
> `docker compose -f <predchozi-soubor> down`), aby nedošlo ke kolizi portů nebo názvů kontejnerů.

### A) Lokální vývoj backendu v IDE (`docker-compose.dev.backend.yaml`)

Spustí pouze databázi MariaDB a Redis v Dockeru, aby bylo možné spouštět a ladit backend přímo z IDE na
`http://localhost:8080` a frontend přes `npm run dev` na `http://localhost:5173`:

```bash
docker compose -f docker-compose.dev.backend.yaml up -d
```

```mermaid
flowchart LR
    vite("<b>Frontend (Vite na hostiteli)</b><br/>http://localhost:5173<br/>npm run dev (HTTP)"):::frontend
    backend("<b>Backend (.NET 10 v IDE)</b><br/>http://localhost:8080<br/>Scalar: / -> /scalar"):::backend

    subgraph app_net["Docker Host — interní síť: app_net (bridge)"]
        direction LR
        db("<b>db</b><br/>mariadb:12.3<br/>Host: 127.0.0.1:3306"):::db
        redis("<b>redis</b><br/>redis:7-alpine<br/>Port hostitele: 127.0.0.1:6379"):::redis
        mariadb_data[("<b>mariadb_data</b><br/>/var/lib/mysql<br/>+ ./database/init (ro)")]:::vol
        redis_data[("<b>redis_data</b><br/>/data")]:::vol
        mariadb_data -.- db
        redis -.- redis_data
    end

    vite -->|" HTTP :8080 (/api/*) "| backend
    backend -->|" TCP :3306 "| db
    backend -->|" TCP :6379 "| redis
    style app_net fill: #f8f9fa, stroke: #666666, stroke-dasharray: 5 5, color: #1f2328
    classDef frontend fill: #fff2cc, stroke: #d6b656, color: #1f2328
    classDef backend fill: #e1d5e7, stroke: #9673a6, color: #1f2328
    classDef db fill: #f8cecc, stroke: #b85450, color: #1f2328
    classDef redis fill: #ffe6cc, stroke: #d79b00, color: #1f2328
    classDef vol fill: #f5f5f5, stroke: #666666, color: #1f2328
```

### B) Lokální vývoj frontendu (`docker-compose.dev.frontend.yaml`)

Spustí celý backendový stack (`db`, `redis`, `backend` v režimu `Development` na HTTP portu `8080`) pro lokální vývoj
frontendu přes `npm run dev` na `http://localhost:5173`. Databáze a Redis zůstávají přístupné pouze uvnitř sítě
`app_net`, takže nekolidují s případnými lokálními instalacemi na hostiteli:

```bash
docker compose -f docker-compose.dev.frontend.yaml up -d --build
```

```mermaid
flowchart LR
    vite("<b>Frontend (Vite na hostiteli)</b><br/>http://localhost:5173<br/>npm run dev (HTTP)"):::frontend
    ide("<b>Vývojář / Prohlížeč</b><br/>Scalar: http://localhost:8080/"):::client

    subgraph app_net["Docker Host — interní síť: app_net (bridge)"]
        direction LR
        backend("<b>backend</b><br/>.NET 10 (Development)<br/>Kestrel HTTP :8080<br/>Host: 127.0.0.1:8080"):::backend
        db("<b>db</b><br/>mariadb:12.3<br/>Interní port: 3306"):::db
        redis("<b>redis</b><br/>redis:7-alpine<br/>Interní port: 6379"):::redis
        dp_keys[("<b>dp_keys</b><br/>/home/app/dp_keys")]:::vol
        mariadb_data[("<b>mariadb_data</b><br/>/var/lib/mysql<br/>+ ./database/init (ro)")]:::vol
        redis_data[("<b>redis_data</b><br/>/data")]:::vol
        backend -->|" TCP :3306 "| db
        backend -->|" TCP :6379 "| redis
        backend -.- dp_keys
        mariadb_data -.- db
        redis -.- redis_data
    end

    vite -->|" HTTP :8080 (/api/*) "| backend
    ide -.->|" HTTP :8080 (/ -> /scalar) "| backend
    style app_net fill: #f8f9fa, stroke: #666666, stroke-dasharray: 5 5, color: #1f2328
    classDef client fill: #dae8fc, stroke: #6c8ebf, color: #1f2328
    classDef frontend fill: #fff2cc, stroke: #d6b656, color: #1f2328
    classDef backend fill: #e1d5e7, stroke: #9673a6, color: #1f2328
    classDef db fill: #f8cecc, stroke: #b85450, color: #1f2328
    classDef redis fill: #ffe6cc, stroke: #d79b00, color: #1f2328
    classDef vol fill: #f5f5f5, stroke: #666666, color: #1f2328
```

### C) Kompletní vývojový stack (`docker-compose.yaml`)

Spustí celý stack včetně reverzní proxy Caddy (`https://localhost/`), Nginx frontendu a backendu v režimu `Development`:

```bash
docker compose up -d --build
```

```mermaid
flowchart LR
    client("<b>Klient / Prohlížeč</b><br/>https://localhost<br/>JWT + HttpOnly Secure Cookie"):::client
    ide("<b>Vývojář / IDE</b><br/>Přímý přístup na hostiteli<br/>Scalar :8080 | DB :3306 | Redis :6379"):::client

    subgraph app_net["Docker Host — interní síť: app_net (bridge)"]
        direction LR
        caddy("<b>caddy</b><br/>caddy:2-alpine<br/>TLS (Interní CA) + Reverse Proxy<br/>Porty: 80, 443, 443/udp"):::caddy
        frontend("<b>frontend</b><br/>Vue.js SPA (nginx)<br/>Interní port: 8080 (HTTP)"):::frontend
        backend("<b>backend</b><br/>.NET 10 (Development)<br/>Kestrel HTTP :8080 (host: 127.0.0.1:8080)<br/>ForwardedHeaders + JWT"):::backend
        db("<b>db</b><br/>mariadb:12.3<br/>Interní :3306 (host: 127.0.0.1:3306)"):::db
        redis("<b>redis</b><br/>redis:7-alpine<br/>Interní :6379 (host 127.0.0.1:6379)"):::redis

        caddy_vol[("<b>Volumes & Config</b><br/>caddy_data (/data)<br/>caddy_config (/config)<br/>./Caddyfile (ro)")]:::vol
        dp_keys[("<b>dp_keys</b><br/>/home/app/dp_keys")]:::vol
        mariadb_data[("<b>mariadb_data</b><br/>/var/lib/mysql<br/>+ ./database/init (ro)")]:::vol
        redis_data[("<b>redis_data</b><br/>/data")]:::vol

        caddy -->|"HTTP :8080 (/*)"| frontend
        caddy -->|"HTTP :8080 (/api/*)<br/>X-Forwarded-Proto: https"| backend
        backend -->|"TCP :3306"| db
        backend -->|"TCP :6379"| redis

        caddy -.- caddy_vol
        backend -.- dp_keys
        mariadb_data -.- db
        redis -.- redis_data
    end

    client -->|"HTTPS :443<br/>HTTP :80"| caddy
    ide -.->|"HTTP :8080 / TCP :3306, :6379"| backend

    style app_net fill:#f8f9fa,stroke:#666666,stroke-dasharray: 5 5,color:#1f2328
    classDef client fill:#dae8fc,stroke:#6c8ebf,color:#1f2328
    classDef caddy fill:#d5e8d4,stroke:#82b366,color:#1f2328
    classDef frontend fill:#fff2cc,stroke:#d6b656,color:#1f2328
    classDef backend fill:#e1d5e7,stroke:#9673a6,color:#1f2328
    classDef db fill:#f8cecc,stroke:#b85450,color:#1f2328
    classDef redis fill:#ffe6cc,stroke:#d79b00,color:#1f2328
    classDef vol fill:#f5f5f5,stroke:#666666,color:#1f2328
```

### D) Ostré produkční nasazení (`docker-compose.prod.yaml`)

1. Vytvoř konfigurační soubor `.env` na serveru, v produkční sekci vyplň reálnou doménu (`DOMAIN`), e-mail pro Let's
   Encrypt (`ACME_EMAIL`) a ve sdílené části silná hesla a podpisový JWT klíč (CORS origin `https://${DOMAIN}` se
   propisuje automaticky):
   ```bash
   cp .env.example .env
   ```
2. Vytvoř samostatný dlouhodobý certifikát pro šifrování Data Protection klíčů. Nepoužívej TLS certifikát Caddy; tento
   certifikát musí být trvale dostupný backendu a jeho privátní klíč musí jít zálohovat. Příklad na Linuxu:
   ```bash
   sudo install -d -m 700 /etc/nnpro/secrets
   sudo openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 \
     -keyout /etc/nnpro/secrets/data-protection-key.pem \
     -out /etc/nnpro/secrets/data-protection-cert.pem \
     -subj "/CN=NNPRO Data Protection"
   openssl rand -base64 48 | tr -d '\n' | sudo tee /etc/nnpro/secrets/data-protection-password >/dev/null
   sudo chmod 600 /etc/nnpro/secrets/data-protection-password
   sudo openssl pkcs12 -export \
     -out /etc/nnpro/secrets/data-protection.pfx \
     -inkey /etc/nnpro/secrets/data-protection-key.pem \
     -in /etc/nnpro/secrets/data-protection-cert.pem \
     -passout file:/etc/nnpro/secrets/data-protection-password
   sudo chmod 700 /etc/nnpro/secrets
   sudo chmod 400 /etc/nnpro/secrets/data-protection-password /etc/nnpro/secrets/data-protection.pfx
   ```
   Uložení klíče PEM si ponech bezpečně jako zálohu. V produkčním `.env` nastav
   `DATA_PROTECTION_CERT_HOSTPATH=/etc/nnpro/secrets/data-protection.pfx` a
   `DATA_PROTECTION_CERT_PASSWORD_HOSTPATH=/etc/nnpro/secrets/data-protection-password`. Tyto hostitelské cesty se liší
   od container paths `/run/secrets/data_protection_pfx` a `/run/secrets/data_protection_password`, na které Compose
   připojí read-only secrets. Startovací skript je přečte jako root, zkopíruje do `/home/app/dppfx` s přístupem pouze
   pro UID `1654` a pak spustí backend jako tento neprivilegovaný uživatel; heslo se nepředává v proměnné prostředí. Již
   existující XML klíče v `dp_keys` se automaticky nepřepíšou; nemaž je ani volume, protože mohou být potřeba k
   dešifrování dříve chráněných dat.
3. Ověř, že ve firewallu / Azure Network Security Group jsou otevřené příchozí porty **`80/tcp`**, **`443/tcp`** a **
   `443/udp`** a DNS záznam `DOMAIN` směřuje na IP adresu serveru.
4. Spusť produkční stack (Docker Compose načte soubor `.env` automaticky):
   ```bash
   docker compose -f docker-compose.prod.yaml up -d --build
   ```
   Backend v produkčním prostředí odmítne start, pokud certifikát nebo jeho heslo chybí či certifikát neobsahuje
   privátní klíč. Pokud chceš certifikát vyměnit, nejprve je potřeba doplnit podporu dešifrování starých klíčů novým
   nasazením; aktuální konfigurace načítá pouze jeden certifikát, takže ho nelze bezpečně vyměnit prostým nahrazením
   souboru.

```mermaid
flowchart LR
    client("<b>Klient / Prohlížeč</b><br/>https://${DOMAIN}<br/>JWT + HttpOnly Secure Cookie"):::client

    subgraph app_net["Docker Host — interní síť: app_net (bridge)"]
        direction LR
        caddy("<b>caddy</b><br/>caddy:2-alpine<br/>TLS (Let's Encrypt) + Load Balancer<br/>Porty: 80, 443, 443/udp"):::caddy
        frontend("<b>frontend</b><br/>Vue.js SPA (nginx)<br/>Interní port: 8080 (HTTP)"):::frontend
        backend("<b>backend (2× repliky)</b><br/>.NET 10 (Production)<br/>Kestrel HTTP :8080 (Round-Robin)<br/>ForwardedHeaders + JWT"):::backend
        db("<b>db</b><br/>mariadb:12.3<br/>Interní port: 3306"):::db
        redis("<b>redis</b><br/>redis:7-alpine (AOF)<br/>Interní port: 6379"):::redis
        caddy_vol[("<b>Volumes & Config</b><br/>caddy_data (/data)<br/>caddy_config (/config)<br/>./Caddyfile (ro)")]:::vol
        dp_keys[("<b>dp_keys (sdílený)</b><br/>/home/app/dp_keys")]:::vol
        mariadb_data[("<b>mariadb_data</b><br/>/var/lib/mysql<br/>+ ./database/init (ro)")]:::vol
        redis_data[("<b>redis_data</b><br/>/data")]:::vol
        caddy -->|" HTTP :8080 (/*) "| frontend
        caddy -->|" HTTP :8080 (/api/*)<br/>X-Forwarded-Proto: https "| backend
        backend -->|" TCP :3306 "| db
        backend -->|" TCP :6379 "| redis
        caddy -.- caddy_vol
        backend -.- dp_keys
        mariadb_data -.- db
        redis -.- redis_data
    end

    client -->|" HTTPS :443<br/>HTTP :80 "| caddy
    style app_net fill: #f8f9fa, stroke: #666666, stroke-dasharray: 5 5, color: #1f2328
    classDef client fill: #dae8fc, stroke: #6c8ebf, color: #1f2328
    classDef caddy fill: #d5e8d4, stroke: #82b366, color: #1f2328
    classDef frontend fill: #fff2cc, stroke: #d6b656, color: #1f2328
    classDef backend fill: #e1d5e7, stroke: #9673a6, color: #1f2328
    classDef db fill: #f8cecc, stroke: #b85450, color: #1f2328
    classDef redis fill: #ffe6cc, stroke: #d79b00, color: #1f2328
    classDef vol fill: #f5f5f5, stroke: #666666, color: #1f2328
```

## 4. Dostupné služby a endpointy

### Vývojová prostředí (`docker-compose.yaml`, `docker-compose.dev.frontend.yaml` a `docker-compose.dev.backend.yaml`)

* **Aplikace přes Caddy (pouze `docker-compose.yaml`):** `https://localhost/` (API na `https://localhost/api/...`)
* **Backend API (přímý přístup):** `http://localhost:8080/api/...` *(otevření kořenové cesty `http://localhost:8080/` v
  režimu Development automaticky přesměruje na dokumentaci `/scalar`)*
* **OpenAPI JSON:** `http://localhost:8080/openapi/v1.json` *(pouze Development)*
* **Scalar dokumentace:** `http://localhost:8080/scalar` *(pouze Development; dostupné i přes přesměrování z `/`)*
* **Health check:** `http://localhost:8080/health`
* **MariaDB:** `127.0.0.1:3306` *(pouze `docker-compose.yaml` a `docker-compose.dev.backend.yaml`)*
* **Redis:** `127.0.0.1:6379` *(pouze `docker-compose.yaml` a `docker-compose.dev.backend.yaml`)*

### Produkční prostředí (`docker-compose.prod.yaml`)

* **Frontend (Vue.js SPA):** `https://<DOMAIN>/`
* **Backend API (Load Balanced):** `https://<DOMAIN>/api/...`
* Backend (`8080`), databáze ani Redis nejsou vystaveny mimo interní síť `app_net`.

Úspěšné JSON API odpovědi používají obálku `{ "data": ..., "metadata": ... }`; chyby jsou vráceny jako `ProblemDetails`.
Stránkované seznamy přijímají `Page` a `PageSize` společně (stránka začíná od 1, velikost je 1–100); podle endpointu lze
přidat `SortBy`, `Descending` a `Filters`. API omezuje provoz na 100 požadavků za minutu z jedné IP adresy; při
překročení vrací `429 Too Many Requests`.

## 5. Autentizace a správa relací

Backend využívá krátkodobé JWT access tokeny (výchozí platnost 10 minut) a dlouhodobé refresh tokeny (1 den). Hodnoty
lze upravit v `appsettings.json`. Podpisový klíč a identita tokenu se konfigurují přes proměnné prostředí
(`JwtOptions__SecretKey`, `JwtOptions__Issuer`, `JwtOptions__Audience`). Aplikace vyžaduje podpisový klíč alespoň 32
bajtů v UTF-8; pro produkci použij náhodný klíč alespoň 64 znaků.

### Auth API Endpointy

| Metoda | Endpoint             | Účel                                                                                                                                                         |
|:-------|:---------------------|:-------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `POST` | `/api/auth/register` | Registrace nového účtu (heslo min. 8 znaků).                                                                                                                 |
| `POST` | `/api/auth/login`    | Přihlášení přes uživatelské jméno nebo e-mail a heslo. Pokud při loginu pošleš dosavadní access token jako Bearer, jeho relace se po úspěšném loginu ukončí. |
| `POST` | `/api/auth/refresh`  | Obnova access tokenu a rotace refresh cookie; tělo požadavku se neposílá.                                                                                    |
| `POST` | `/api/auth/logout`   | Odhlášení aktuální relace.                                                                                                                                   |

### Integrace s frontendem a bezpečnost

Access token backend vrací v JSON pod `data.accessToken`. Frontend ho drží pouze v paměti a posílá v hlavičce
`Authorization` jako Bearer token.

Refresh token backend nastavuje jako `HttpOnly; Secure; SameSite=Lax` cookie s cestou `/api/auth`; v databázi uchovává
pouze jeho hash. JavaScript cookie nepřečte. U *cross-origin* požadavků použij ve `fetch` `credentials: "include"`, v
Axiosu `withCredentials: true` (login, registrace, refresh i logout). CORS povoluje credentials jen nakonfigurovaným
originům.

Po obnovení stránky frontend zavolá `/api/auth/refresh` a access token uloží z odpovědi. Při `401` z chráněného API může
frontend jednou obnovit token a původní požadavek zopakovat; pokud refresh vrátí `401`, musí uživatele odhlásit. Refresh
endpoint vyžaduje hlavičku `Origin` odpovídající nakonfigurovanému originu nebo originu samotného API.

Refresh tokeny se při obnově rotují. Opětovné použití spotřebovaného tokenu zneplatní jeho tokenovou rodinu (konkrétní
relaci), ne ostatní relace uživatele. Access tokeny se při revokaci blokují v Redis do konce jejich platnosti.

Cookie s `SameSite=Lax` funguje pro frontend a API na stejné doméně/`site` (v produkci i v `docker-compose.yaml` běží
obojí pod jednou originou `https://<DOMAIN>` / `https://localhost` přes Caddy; při lokálním vývoji přes Vite na
`http://localhost:5173` proti portu `8080` jde stále o stejný `site` `localhost` a moderní prohlížeče považují
`localhost` za důvěryhodný kontext i pro `Secure` cookies). Pro *cross-origin* vývoj je potřeba povolit přesný origin
frontendu v `CorsSettings:AllowedOrigins`.

### Administrátorské funkce (Role: Admin)

Administrátoři mohou spravovat relace uživatelů:

* `GET /api/admin/users/{userId}/sessions` – Výpis všech aktivních relací uživatele.
* `DELETE /api/admin/users/{userId}/sessions/{sessionId}` – Ukončení jedné konkrétní relace (`sessionId` odpovídá ID
  rodiny tokenů z výpisu).
* `DELETE /api/admin/users/{userId}/sessions` – Okamžité odhlášení uživatele ze všech zařízení.

### Vývojové prostředí (Seeding)

Při spuštění v režimu `Development` se automaticky vytvoří testovací účty (`admin/admin`, `student/student`,
`instructor/instructor`, `student2/student2`, `instructor2/instructor2`, `student3/student3`, `instructor3/instructor3`)
a ukázkové kurzy. Tento seed se v produkčním prostředí nespouští.

## 6. Důležité poznámky pro vývojáře a provoz

* **Automatické EF Core migrace a bezpečný seeding (Development):** Při startu v režimu `Development` backend
  automaticky aplikuje EF Core migrace (`dbContext.Database.MigrateAsync()`) a naplní testovací data přes
  `DbInitializer` chráněný databázovým advisory lockem `GET_LOCK` a transakcí.
* **Bezstavový backend (2 repliky) a komprese odpovědí:** Obě produkční repliky backendu sdílejí volume `dp_keys`
  (`/home/app/dp_keys`) a používají stejný privátní Data Protection certifikát připojený jako Docker secret; nově
  vytvořené klíče jsou šifrované před uložením. Zálohuj společně obsah `dp_keys` i odpovídající certifikát s privátním
  klíčem — ztráta certifikátu znemožní dešifrovat zašifrované klíče. Ostatní sdílený stav je v **Redis** a **MariaDB**.
  Backend automaticky komprimuje odpovědi pomocí **Brotli** a **Gzip** (`CompressionLevel.Fastest`, včetně
  `application/problem+json`).
* **MariaDB verze:** Databáze používá image `mariadb:12.3` s příznakem `MARIADB_AUTO_UPGRADE=1`, který při startu
  umožňuje automatickou aktualizaci systémových tabulek.
* **Lokální self-signed certifikát v prohlížeči:** Při lokálním spuštění přes Caddy (`docker-compose.yaml` na
  `https://localhost`) prohlížeč zobrazí varování před lokálním certifikátem vygenerovaným Caddy — stačí potvrdit
  pokračování na stránku (případně lze v Chrome/Edge zapnout `chrome://flags/#allow-insecure-localhost`).
* **Git:** Soubor `.env` obsahuje citlivé údaje (hesla k databázi, podpisový JWT klíč) a nesmí být součástí Git
  repozitáře.
