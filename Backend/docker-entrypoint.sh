#!/bin/sh
set -eu

certificate_source=/run/secrets/data_protection_pfx
password_source=/run/secrets/data_protection_password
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

if [ ! -f "$certificate_source" ] || [ ! -f "$password_source" ]; then
    echo "Data Protection secrets must be files, not directories; check the configured Docker secret sources." >&2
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

exec su-exec "$app_uid:$app_uid" "$@"