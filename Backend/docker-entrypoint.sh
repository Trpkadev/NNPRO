#!/bin/sh
set -eu

secret_dir=/run/secrets
certificate_source="$secret_dir/data_protection_pfx"
password_source="$secret_dir/data_protection_password"

if [ "${ASPNETCORE_ENVIRONMENT:-}" = "Development" ] && [ -d "$secret_dir" ] && [ -w "$secret_dir" ]; then
    for file in "$certificate_source" "$password_source"; do
        if [ -d "$file" ]; then
            rmdir "$file" 2>/dev/null || {
                echo "Expected '$file' to be a file, but found a non-empty directory." >&2
                exit 1
            }
        fi
    done

    if [ ! -f "$certificate_source" ] || [ ! -s "$certificate_source" ] || [ ! -f "$password_source" ] || [ ! -s "$password_source" ]; then
        if ! command -v openssl >/dev/null 2>&1; then
            echo "OpenSSL is required to initialize development Data Protection secrets." >&2
            exit 1
        fi

        old_umask=$(umask)
        umask 077

        tmp_dir=$(mktemp -d /tmp/dp-init.XXXXXX)
        trap 'rm -rf "$tmp_dir"' EXIT INT TERM

        openssl rand -base64 48 | tr -d '\r\n' > "$tmp_dir/password"
        openssl req -x509 -newkey rsa:3072 -sha256 -nodes -days 3650 \
            -keyout "$tmp_dir/dp-key.pem" \
            -out "$tmp_dir/dp-cert.pem" \
            -subj "/CN=NNPRO Data Protection"
        openssl pkcs12 -export \
            -out "$tmp_dir/cert.pfx" \
            -inkey "$tmp_dir/dp-key.pem" \
            -in "$tmp_dir/dp-cert.pem" \
            -passout "file:$tmp_dir/password"

        # Match the host bind-mount owner (e.g. local IDE user) while keeping strict 0600 permissions
        secret_owner=$(stat -c '%u:%g' "$secret_dir" 2>/dev/null || echo "0:0")

        mv -f "$tmp_dir/password" "$password_source"
        mv -f "$tmp_dir/cert.pfx" "$certificate_source"
        chown "$secret_owner" "$password_source" "$certificate_source"
        chmod 600 "$password_source" "$certificate_source"

        rm -rf "$tmp_dir"
        trap - EXIT INT TERM
        umask "$old_umask"
    fi
fi

certificate_runtime_path="${DataProtection__CertificatePath:-}"
password_runtime_path="${DataProtection__CertificatePasswordFile:-}"
app_uid="${APP_UID:-1654}"

if [ -z "$certificate_runtime_path" ] || [ -z "$password_runtime_path" ]; then
    echo "Data Protection runtime certificate and password paths must be configured." >&2
    exit 1
fi

case "$certificate_runtime_path:$password_runtime_path" in
    /home/app/dppfx/*:/home/app/dppfx/*) ;;
    *)
        echo "Data Protection runtime files must be placed under /home/app/dppfx." >&2
        exit 1
        ;;
esac

if [ ! -f "$certificate_source" ] || [ ! -s "$certificate_source" ] || [ ! -f "$password_source" ] || [ ! -s "$password_source" ]; then
    echo "Data Protection secrets must be non-empty files, not directories; check the configured secret sources." >&2
    exit 1
fi

if [ ! -r "$certificate_source" ] || [ ! -r "$password_source" ]; then
    echo "Data Protection secret files are not readable by the container startup process." >&2
    exit 1
fi

install -d -o "$app_uid" -g "$app_uid" -m 700 /home/app/dppfx "$(dirname "$certificate_runtime_path")" "$(dirname "$password_runtime_path")"
chown "$app_uid:$app_uid" /home/app/dppfx
chmod 700 /home/app/dppfx

cp "$certificate_source" "$certificate_runtime_path"
cp "$password_source" "$password_runtime_path"
chown "$app_uid:$app_uid" "$certificate_runtime_path" "$password_runtime_path"
chmod 400 "$certificate_runtime_path" "$password_runtime_path"

UPLOAD_DIR="${FileStorageOptions__RootPath:-/app/uploads}"
mkdir -p "$UPLOAD_DIR"
chown "$app_uid:$app_uid" "$UPLOAD_DIR"

LOG_DIR_PATH="${LoggingFileOptions__LogDirectory:-/app/logs}"
mkdir -p "$LOG_DIR_PATH"
chown "$app_uid:$app_uid" "$LOG_DIR_PATH"

exec su-exec "$app_uid:$app_uid" "$@"