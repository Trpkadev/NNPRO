# NNPRO E-Learning System

E-learningová platforma pro správu kurzů, studijních materiálů, kvízů a sledování průchodu studiem. Systém umožňuje
lektorům vytvářet a spravovat kurzy a studentům studovat lekce, plnit kvízy a sledovat průchod kurzem s rozlišením rolí
**Správce (`Admin`)**, **Lektor (`Instructor`)** a **Student (`Student`)**.

---

## 1. Architektura a přehled prostředí

Projekt využívá sdílený základ **`docker-compose.base.yaml`**, ze kterého pomocí klíče `extends` dědí jednotlivé
spustitelné konfigurace podle účelu použití:

| Soubor                             | Účel                                                                        | Spuštěné služby                                               |
|:-----------------------------------|:----------------------------------------------------------------------------|:--------------------------------------------------------------|
| `docker-compose.dev.backend.yaml`  | Lokální vývoj backendu v IDE (pouze DB + Redis v Dockeru)                   | `db`, `redis`                                                 |
| `docker-compose.dev.frontend.yaml` | Lokální vývoj frontendu (`npm run dev` na `:5173`, backend stack v Dockeru) | `db`, `redis`, `backend` (Development, HTTP `:8080`)          |
| `docker-compose.yaml`              | Kompletní vývojový stack v Dockeru včetně HTTPS proxy                       | `caddy`, `frontend`, `backend` (Development), `db`, `redis`   |
| `docker-compose.prod.yaml`         | Ostré produkční nasazení na Linux serveru                                   | `caddy`, `frontend`, `backend` (2× Production), `db`, `redis` |

> **Poznámka k `docker-compose.base.yaml`:** Základní soubor definuje společné parametry služeb (image, healthchecky,
> interní síť `app_net`, připojení `dp_keys` a výchozí proměnné prostředí). Nespouští se samostatně — jednotlivá
> prostředí z něj dědí a doplňují pouze své rozdíly (mapování portů, počet replik, `target` buildu, `depends_on` a
> deklarace volumes).

### Síťová architektura a TLS

* **Jediný vstupní bod (Caddy):** V konfiguracích `docker-compose.yaml` a `docker-compose.prod.yaml` vystavuje porty
  `80/tcp`, `443/tcp` a `443/udp` reverzní proxy **Caddy**. V produkci automaticky získává a obnovuje certifikáty od
  **Let's Encrypt**; při lokálním spuštění (`DOMAIN=localhost`) si automaticky generuje vlastní lokální certifikát přes
  interní CA.
* **Interní komunikace po HTTP:** Uvnitř privátní Docker sítě `app_net` komunikují služby čistě po HTTP (backend na
  portu `8080`); TLS certifikát pro Kestrel není potřeba. Backend používá samostatný PFX certifikát pro šifrování Data
  Protection klíčů:
    * Ve vývojových konfiguracích (`docker-compose.yaml`, `docker-compose.dev.frontend.yaml`) je složka `.secrets`
      připojena do `/run/secrets` a chybějící PFX certifikát i heslo se při prvním startu automaticky vygenerují.
    * V produkci (`docker-compose.prod.yaml`) se hostitelské cesty k PFX a souboru s heslem nastavují v `.env`
      proměnnými `DataProtection__CertificatePath` a `DataProtection__CertificatePasswordFile` a Compose je připojuje
      jako read-only Docker secrets do `/run/secrets/`.
* **Load balancing:** V `docker-compose.prod.yaml` Caddy rozkládá požadavky na `/api/*` (**round-robin**) mezi **2
  repliky backendu**, zatímco ostatní cesty (`/*`) směruje na kontejner s Vue.js aplikací.

---

## 2. Prerekvizity a konfigurace prostředí

Všechny Docker příkazy spouštěj z kořene repozitáře. Před prvním spuštěním vytvoř konfigurační soubor `.env` ze sdílené
šablony (používá se pro vývoj i produkci):

```bash
cp .env.example .env
```

> **Poznámka k `.env`:** Docker Compose umí interpolovat proměnné, ale databázové připojovací řetězce se automaticky
> nesynchronizují s `DB_PASSWORD`. Při změně hesla proto aktualizuj i `DOCKER_DB_CONNECTION_STRING` a
> `ConnectionStrings__DefaultConnection`. V `.env` také nastav vlastní náhodný podpisový klíč
> `JwtOptions__SecretKey` (minimálně 32 bajtů, v produkci doporučeno alespoň 64 znaků) — bez něj aplikace při startu
> selže na validaci konfigurace.

* **Vývoj v Dockeru:** Kestrel certifikát nepotřebuje; lokální HTTPS prohlížeče zajišťuje Caddy. Vývojové Compose
  konfigurace (`docker-compose.yaml` a `docker-compose.dev.frontend.yaml`) připojují složku `.secrets` do
  `/run/secrets`. Při prvním startu kontejneru `backend` startovací skript (`docker-entrypoint.sh`) automaticky
  vygeneruje `.secrets/data_protection_pfx` a `.secrets/data_protection_password`, pokud ještě neexistují. Při dalších
  spuštěních už existující soubory znovu použije.
    * Startovací skript zkopíruje certifikát a heslo do `/home/app/dppfx` s právy `400` pouze pro UID `1654` a poté
      spustí backend jako neprivilegovaný uživatel. XML klíče Data Protection se ukládají do pojmenovaného volume
      `dp_keys` na `/home/app/dp_keys` (ověření: `docker compose exec backend ls -la /home/app/dp_keys`).
* **Vývoj přímo na hostiteli (mimo Docker):** Také lokální backend spuštěný přímo z IDE vyžaduje konfiguraci Data
  Protection (adresář klíčů, PFX a soubor s heslem). Výchozí cesty v `.env.example` míří do složky `.secrets` v kořeni
  repozitáře (`./.secrets/dataprotectionkeys`, `./.secrets/data_protection_pfx`,
  `./.secrets/data_protection_password`). Pokud jsi už alespoň jednou spustil vývojový backend v Dockeru
  (`docker-compose.yaml` nebo `docker-compose.dev.frontend.yaml`), PFX certifikát a heslo ve `.secrets` už existují
  (případně je lze vygenerovat přes `openssl` podle produkčního postupu). Frontend běží lokálně přes HTTP
  (`http://localhost:5173`), backend z IDE na `http://localhost:8080`. Kořenový `.env` obsahuje proměnné pro Docker i
  lokální připojení backendu k databázi a Redis na `localhost`. Pro frontend zadej:
  ```bash
  cd frontend
  cp .env.example .env
  npm install
  npm run dev
  ```
  Frontend používá `VITE_API_URL` (výchozí `/api` přes Vite proxy na `http://localhost:8080`, případně přímé URL);
  backend spusť z IDE nebo přes `docker-compose.dev.frontend.yaml`. Potřebuješ Node.js `^22.18` nebo `>=24.12` a npm.
  Vývojový profil backendu povoluje CORS pro Vite (`http://localhost:5173`, `https://localhost:5173`) i lokální Caddy
  (`https://localhost`). Certifikát není potřeba, pokud backend spouštíš přes HTTP; pro HTTPS profil Kestrelu:
  ```bash
  dotnet dev-certs https --trust
  ```

---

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

Spustí celý stack včetně reverzní proxy Caddy (`https://localhost/`), frontendu a backendu v režimu `Development`:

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
        redis("<b>redis</b><br/>redis:7-alpine<br/>Interní :6379 (host: 127.0.0.1:6379)"):::redis
        caddy_vol[("<b>Volumes & Config</b><br/>caddy_data (/data)<br/>caddy_config (/config)<br/>./Caddyfile (ro)")]:::vol
        dp_keys[("<b>dp_keys</b><br/>/home/app/dp_keys")]:::vol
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
    ide -.->|" HTTP :8080 / TCP :3306, :6379 "| backend
    style app_net fill: #f8f9fa, stroke: #666666, stroke-dasharray: 5 5, color: #1f2328
    classDef client fill: #dae8fc, stroke: #6c8ebf, color: #1f2328
    classDef caddy fill: #d5e8d4, stroke: #82b366, color: #1f2328
    classDef frontend fill: #fff2cc, stroke: #d6b656, color: #1f2328
    classDef backend fill: #e1d5e7, stroke: #9673a6, color: #1f2328
    classDef db fill: #f8cecc, stroke: #b85450, color: #1f2328
    classDef redis fill: #ffe6cc, stroke: #d79b00, color: #1f2328
    classDef vol fill: #f5f5f5, stroke: #666666, color: #1f2328
```

### D) Ostré produkční nasazení (`docker-compose.prod.yaml`)

1. Vytvoř konfigurační soubor `.env` na serveru, v produkční sekci vyplň reálnou doménu (`DOMAIN`), e-mail pro Let's
   Encrypt (`ACME_EMAIL`) a ve sdílené části silná hesla (včetně `DOCKER_DB_CONNECTION_STRING`) a podpisový klíč
   `JwtOptions__SecretKey` (CORS origin `https://${DOMAIN}` se propisuje automaticky):
   ```bash
   cp .env.example .env
   ```
2. Vytvoř samostatný dlouhodobý certifikát pro šifrování Data Protection klíčů mimo adresář repozitáře (aby se při
   aktualizaci kódu omylem nesmazal). Nepoužívej TLS certifikát Caddy; tento certifikát musí být trvale dostupný
   backendu a jeho privátní klíč musí jít zálohovat. Příklad na Linuxu:
   ```bash
   sudo install -d -m 700 /etc/nnpro/secrets
   sudo openssl req -x509 -newkey rsa:3072 -sha256 -nodes -days 3650 \
     -keyout /etc/nnpro/secrets/dataprotection-key.pem \
     -out /etc/nnpro/secrets/dataprotection-cert.pem \
     -subj "/CN=NNPRO Production Data Protection"
   openssl rand -base64 48 | tr -d '\r\n' | sudo tee /etc/nnpro/secrets/dataprotectionpassword >/dev/null
   sudo chmod 600 /etc/nnpro/secrets/dataprotectionpassword
   sudo openssl pkcs12 -export \
     -out /etc/nnpro/secrets/dataprotection.pfx \
     -inkey /etc/nnpro/secrets/dataprotection-key.pem \
     -in /etc/nnpro/secrets/dataprotection-cert.pem \
     -passout file:/etc/nnpro/secrets/dataprotectionpassword
   sudo chmod 700 /etc/nnpro/secrets
   sudo chmod 400 /etc/nnpro/secrets/dataprotectionpassword /etc/nnpro/secrets/dataprotection.pfx
   ```
   Uložení klíče `dataprotection-key.pem` si ponech bezpečně jako zálohu. V produkčním `.env` nastav:
   ```env
   DataProtection__CertificatePath=/etc/nnpro/secrets/dataprotection.pfx
   DataProtection__CertificatePasswordFile=/etc/nnpro/secrets/dataprotectionpassword
   ```
   Tyto hostitelské cesty se liší od container paths `/run/secrets/data_protection_pfx` a
   `/run/secrets/data_protection_password`, na které Compose připojí read-only secrets. Startovací skript je přečte jako
   root, zkopíruje do `/home/app/dppfx` s přístupem pouze pro UID `1654` a pak spustí backend jako tento neprivilegovaný
   uživatel; heslo se nepředává v proměnné prostředí. Již existující XML klíče v `dp_keys` se automaticky nepřepíšou;
   nemaž je ani volume, protože mohou být potřeba k dešifrování dříve chráněných dat.
3. Ověř, že ve firewallu / Azure Network Security Group jsou otevřené příchozí porty **`80/tcp`**, **`443/tcp`** a
   **`443/udp`** a DNS záznam `DOMAIN` směřuje na IP adresu serveru.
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

---

## 4. Dostupné služby, endpointy a testování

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

* **Frontend (Vue 3 SPA):** `https://<DOMAIN>/`
* **Backend API (Load Balanced):** `https://<DOMAIN>/api/...`
* Backend (`8080`), databáze ani Redis nejsou vystaveny mimo interní síť `app_net`.

Úspěšné JSON API odpovědi používají obálku `{ "data": ..., "metadata": ... }`; chyby jsou vráceny jako `ProblemDetails`
(lokalizace `en` a `cs` podle hlavičky `Accept-Language`). Stránkované seznamy přijímají `Page` a `PageSize` společně
(stránka začíná od 1, velikost je 1–100); podle endpointu lze přidat `SortBy`, `Descending` a `Filters`.

API uplatňuje rate limiting v Redisu (`RateLimitingOptions`, při překročení vrací `429 Too Many Requests`, s normalizací
IPv6 na `/64`):

* **Autentizační endpointy (`/api/auth/*`):** výchozích 10 požadavků za minutu na endpoint a IP adresu.
* **Zápis do kurzu (`POST /api/enrollments`):** výchozích 5 požadavků za minutu na uživatele nebo IP adresu.
* **Ostatní endpointy:** výchozích 100 požadavků za minutu pro čtení (`GET`, `HEAD`) a 30 požadavků za minutu pro zápis
  na
  přihlášeného uživatele nebo IP adresu (u neidentifikovaných požadavků 20 čtení / 5 zápisů).

### Spuštění testů

* **Backend (Unit + Integration přes Testcontainers):**
  ```bash
  dotnet test Backend/Backend.sln
  ```
* **Frontend (Unit, typová kontrola, lint, E2E Playwright):**
  ```bash
  cd frontend
  npm run test:unit
  npm run type-check
  npm run lint
  npm run test:e2e   # vyžaduje běžící backend na :8080 v režimu Development
  ```

---

## 5. Autentizace, role a kvízový engine

Backend využívá krátkodobé JWT access tokeny (výchozí platnost 10 minut) držené frontendem pouze v paměti a dlouhodobé
refresh tokeny (výchozí platnost 1 den) v `HttpOnly; Secure` cookie (s atributem `SameSite=None` při cross-origin
konfiguraci `CorsSettings:AllowedOrigins`, jinak `SameSite=Strict`). Při každém obnovení (`POST /api/auth/refresh`) se
refresh token rotuje (s výchozí 5sekundovou ochrannou lhůtou pro souběžné požadavky; znovupoužití po této lhůtě
zneplatní celou tokenovou rodinu) a při odhlášení, změně profilu nebo změně role se aktivní JWT okamžitě zneplatňují
v Redis blacklistu.

* **Role v systému:** `Admin` (správa uživatelů, rolí, relací a všech kurzů), `Instructor` (tvorba a správa vlastních
  kurzů, sekcí, lekcí, kvízů, otázek, souborů a zapsaných studentů) a `Student` (procházení katalogu, zápis do veřejných
  i klíčem chráněných kurzů, sledování dokončení lekcí a plnění kvízů).
* **Kvízový engine:** Podporuje otázky typu jednoznačná volba, výběr více odpovědí a pravda/nepravda s binárním
  bodováním každé otázky, prahovou úspěšností, volitelným časovým limitem (včetně tolerance síťového zpoždění), zámky
  proti souběžným pokusům a deterministickým mícháním otázek/odpovědí.
* **Vývojové prostředí (Seeding):** Při spuštění v režimu `Development` se automaticky vytvoří testovací účty
  (`admin/admin`, `student/student`, `instructor/instructor`, `student2/student2`, `instructor2/instructor2`,
  `student3/student3`, `instructor3/instructor3`) a ukázkové kurzy. Tento seed se v produkčním prostředí nespouští.

---

## 6. Důležité poznámky pro vývojáře a provoz

* **Automatické EF Core migrace a bezpečný seeding (Development):** Při startu v režimu `Development` backend
  automaticky aplikuje EF Core migrace (`dbContext.Database.MigrateAsync()`) a naplní testovací data přes
  `DbInitializer` chráněný databázovým advisory lockem `GET_LOCK` a transakcí.
* **Bezstavový backend (2 repliky) a komprese odpovědí:** Obě produkční repliky backendu sdílejí volume `dp_keys`
  (`/home/app/dp_keys`) a používají stejný privátní Data Protection certifikát připojený jako Docker secret; nově
  vytvořené klíče jsou šifrované před uložením. Zálohuj společně obsah `dp_keys` i odpovídající certifikát s privátním
  klíčem — ztráta certifikátu znemožní dešifrovat zašifrované klíče. Ostatní sdílený stav je v **Redis** a **MariaDB**.
  Backend automaticky komprimuje odpovědi pomocí **Brotli** a **Gzip** (`CompressionLevel.Fastest`, mimo `/api/auth`).
* **Úložiště souborů a asynchronní mazání na pozadí:** Nahrávání souborů (`POST /api/files`, `multipart/form-data`)
  ověřuje MIME typ, příponu, magické bajty hlavičky souboru, velikostní limit (`FileStorageOptions:MaxFileSizeBytes`,
  výchozí 100 MB) i uživatelské a globální kvóty. Smazané soubory (`DELETE /api/files/{fileId}`) jsou nejprve označeny
  jako smazané v databázi (`DeletedAtUtc`) a fyzicky z disku je odstraňuje služba na pozadí (`FileCleanupService`) po
  uplynutí retenční doby (`FileStorageOptions:DeletedFileRetentionSeconds`, výchozí 3600 s).
* **MariaDB verze:** Databáze používá image `mariadb:12.3` s příznakem `MARIADB_AUTO_UPGRADE=1`, který při startu
  umožňuje automatickou aktualizaci systémových tabulek.
* **Lokální self-signed certifikát v prohlížeči:** Při lokálním spuštění přes Caddy (`docker-compose.yaml` na
  `https://localhost`) prohlížeč zobrazí varování před lokálním certifikátem vygenerovaným Caddy — stačí potvrdit
  pokračování na stránku (případně lze v Chrome/Edge zapnout `chrome://flags/#allow-insecure-localhost`).
* **Podrobná dokumentace a Git:** Detailní technické popisy najdeš v [`docs/backend.md`](docs/backend.md) a [
  `docs/frontend.md`](docs/frontend.md). Soubor `.env` i složka `.secrets/` obsahují citlivé údaje (hesla k databázi,
  podpisový JWT klíč, privátní Data Protection certifikát) a nesmí být součástí Git repozitáře.