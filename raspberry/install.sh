#!/bin/sh
# Installa il server del commutatore antenne come servizio systemd.
# Uso (dalla cartella che contiene questo file):  sudo sh install.sh
set -e
DIR=/opt/antenna-server

if [ "$(id -u)" -ne 0 ]; then
    echo "Eseguire con sudo: sudo sh install.sh"
    exit 1
fi

echo "== Installazione Mono (runtime minimo)"
apt-get update
apt-get install -y mono-runtime libmono-system4.0-cil libmono-system-core4.0-cil

if systemctl is-active --quiet mosquitto 2>/dev/null; then
    echo "ATTENZIONE: mosquitto e' attivo e occupa la porta 1883."
    echo "Fermalo (sudo systemctl disable --now mosquitto) oppure cambia mqtt_port nel file .ini"
fi

echo "== Utente di servizio 'antenna'"
id antenna >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin antenna

echo "== Copia dei file in $DIR"
mkdir -p "$DIR"
cp AntennaServer.exe "$DIR/"
if [ -f "$DIR/antenna-server.ini" ]; then
    echo "   configurazione esistente mantenuta: $DIR/antenna-server.ini"
else
    cp antenna-server.ini "$DIR/"
fi
chown -R antenna:antenna "$DIR"
chmod 600 "$DIR/antenna-server.ini"

echo "== Servizio systemd"
cp antenna-server.service /etc/systemd/system/
systemctl daemon-reload
systemctl enable antenna-server
systemctl restart antenna-server
sleep 3
systemctl status --no-pager antenna-server || true

if grep -q '^mqtt_pass=CAMBIAMI' "$DIR/antenna-server.ini"; then
    echo
    echo "ATTENZIONE: cambia mqtt_pass in $DIR/antenna-server.ini e poi: sudo systemctl restart antenna-server"
fi
echo
echo "Log:  journalctl -u antenna-server -f"
