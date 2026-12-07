#!/bin/sh
set -eu

dev_secret_dir=/run/dp-secrets
certificate_source="$dev_secret_dir/dataprotection.pfx"
password_source="$dev_secret_dir/dataprotectionpassword"
key_dir="$dev_secret_dir/dataprotectionkeys"

if [ -d "$dev_secret_dir" ] && [ -w "$dev_secret_dir" ]; then
    mkdir -p "$key_dir"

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

        umask 022
        openssl rand -base64 48 | tr -d '\r\n' > "$password_source.tmp"
        openssl req -x509 -newkey rsa:3072 -sha256 -nodes -days 3650 \
            -keyout /tmp/dp-key.pem \
            -out /tmp/dp-cert.pem \
            -subj "/CN=NNPRO Data Protection"
        openssl pkcs12 -export \
            -out "$certificate_source.tmp" \
            -inkey /tmp/dp-key.pem \
            -in /tmp/dp-cert.pem \
            -passout "file:$password_source.tmp"

        rm -f /tmp/dp-key.pem /tmp/dp-cert.pem
        chmod 644 "$password_source.tmp" "$certificate_source.tmp"
        mv -f "$password_source.tmp" "$password_source"
        mv -f "$certificate_source.tmp" "$certificate_source"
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

exec su-exec "$app_uid:$app_uid" "$@"
