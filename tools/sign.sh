#!/bin/bash
# Signs Windows exe files with Jsign (https://github.com/ebourg/jsign), used by build.sh when SIGN=tools/sign.sh.
# Settings come from environment variables (in CI: repository secrets), never from this file:
#   SIGN_STORETYPE  e.g. TRUSTEDSIGNING (Azure Artifact Signing), ESIGNER (SSL.com), DIGICERTONE, CERTUM, PKCS12
#   SIGN_KEYSTORE   e.g. weu.codesigning.azure.net (the Artifact Signing endpoint of your region)
#   SIGN_ALIAS      e.g. <account>/<certificate profile> for Artifact Signing
#   SIGN_STOREPASS  the password or credentials, e.g. <tenant id>|<client id>|<client secret> for Artifact Signing
#   SIGN_TSA        optional timestamp server (default DigiCert, "off" for none): keeps the signature valid after the certificate expires
#   JSIGN_JAR       path to jsign.jar
set -euo pipefail
: "${JSIGN_JAR:?JSIGN_JAR is not set}"
: "${SIGN_STORETYPE:?SIGN_STORETYPE is not set}"
: "${SIGN_ALIAS:?SIGN_ALIAS is not set}"
args=(--storetype "$SIGN_STORETYPE" --alias "$SIGN_ALIAS" --alg SHA-256
      --name "Autoclicker" --url "https://github.com/MundoBadiPT/Autoclicker" --replace)
[ -n "${SIGN_KEYSTORE:-}" ] && args+=(--keystore "$SIGN_KEYSTORE")
tsa="${SIGN_TSA:-http://timestamp.digicert.com,http://timestamp.sectigo.com}"
[ "$tsa" != "off" ] && args+=(--tsaurl "$tsa" --tsmode RFC3161)
# Jsign reads the password from the variable itself, so it never shows up in the process list or the log
[ -n "${SIGN_STOREPASS:-}" ] && args+=(--storepass env:SIGN_STOREPASS)
java -jar "$JSIGN_JAR" "${args[@]}" "$@"
echo "Signed: $*"
