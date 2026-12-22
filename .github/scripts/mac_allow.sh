#!/bin/bash
# Lets Autoclicker click on GitHub's test Macs, where nobody can press the switch in System Settings. Only for apple.yml.
set -e
[ -n "$GITHUB_ACTIONS" ] || { echo "Only for GitHub's Macs"; exit 1; }
DB="/Library/Application Support/com.apple.TCC/TCC.db"
for service in kTCCServiceAccessibility kTCCServicePostEvent kTCCServiceListenEvent; do
  sudo sqlite3 "$DB" "INSERT OR REPLACE INTO access (service, client, client_type, auth_value, auth_reason, auth_version, indirect_object_identifier_type, indirect_object_identifier, flags)
    VALUES ('$service', 'com.mundobadipt.autoclicker.mac', 0, 2, 4, 1, 0, 'UNUSED', 0);"
done
sudo killall tccd 2>/dev/null || true
