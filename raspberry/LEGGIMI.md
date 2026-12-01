# Server commutatore antenne per Raspberry Pi

Broker MQTT + comando della scheda relè Dingtian, senza interfaccia grafica.
AetherSDR si collega al Raspberry invece che all'exe sul PC.

- `ant/select` = `1`…`6` → seleziona l'antenna (l'interblocco lo fa la scheda, "Input Mutual Control")
- `ant/select` = `0` → **tutte a massa**: spegne tutti i relè, lo switch mette a massa tutte le porte
  (utile contro i fulmini quando non operi; rifiutato in TX come gli altri cambi)
- `ant/selected` (retained) → antenna attiva, letta dallo stato reale dei relè ("tutte a massa" se nessuna)
- `ant/online` (retained) → `online` / `scheda non raggiungibile` / `offline` (alla chiusura del servizio)
- `ant/auto` = `on` / `off` / `toggle` → cambio automatico per banda; `ant/auto/state` (retained) ne riporta lo stato
- `aethersdr/radio/state` (da AetherSDR) → TX e frequenza, per il blocco in TX e il cambio automatico

## Blocco in TX e cambio automatico per banda
- Con `tx_interlock=1`, mentre la radio è in TX ogni cambio (MQTT, automatico) viene rifiutato;
  su `ant/selected` compare per un momento "… - bloccato in TX".
- Il cambio automatico scatta **quando cambia la banda**, secondo `band_20m=3`, `band_40m=4`, …
  (`0` = nessun cambio su quella banda). Una scelta manuale dentro la stessa banda resta valida.
  Se la banda cambia durante il TX, il cambio avviene alla fine del TX.
- All'attivazione (`ant/auto` = `on`) l'antenna si allinea subito alla banda corrente.
- Se lo stato radio non arriva (topic non abilitato) o AetherSDR si disconnette dal broker, lo stato è
  "sconosciuto": i cambi manuali sono **consentiti** e l'automatismo resta fermo.
- È un blocco software (latenza di qualche centinaio di ms tra il TX e la notifica): non sostituisce
  un interblocco hardware (TX inhibit / PTT dell'amplificatore) se usi alte potenze.

## Requisiti
- **Scheda Dingtian configurata con *Input Mutual Control*** (Enable; ingresso I*n* ON → accendi R*n*,
  spegni tutti gli altri relè). Senza questa configurazione le altre antenne non si spengono.
  Istruzioni e verifica nel README principale, sezione *Preparazione della scheda Dingtian*.
- Raspberry Pi con Raspberry Pi OS (Bookworm consigliato), in rete con la scheda relè
- Indirizzo IP fisso (o prenotazione DHCP) per il Raspberry: AetherSDR deve sapere dove collegarsi
- Porta 1883 libera (se usi già Mosquitto sul Raspberry, fermalo o cambia `mqtt_port`)

## Installazione
1. Modifica `antenna-server.ini`: IP/credenziali della scheda, nomi antenne e **`mqtt_pass`**.
2. Copia la cartella sul Raspberry (dal PC, in PowerShell):
   ```
   scp -r raspberry pi@<IP-RASPBERRY>:~/antenna-server
   ```
3. Sul Raspberry:
   ```
   cd ~/antenna-server
   sudo sh install.sh
   ```
   Lo script installa Mono, crea l'utente di servizio `antenna`, copia i file in `/opt/antenna-server`
   e avvia il servizio `antenna-server` (riparte da solo al riavvio e in caso di errore).

## Configurazione AetherSDR (Settings → MQTT...)
| Scheda | Valore |
|---|---|
| Broker | Host `<IP-RASPBERRY>`, Port `1883`, User/Password come `mqtt_user`/`mqtt_pass` |
| Subscriptions | `ant/selected`, Display ✔ |
| Subscriptions | `ant/auto/state`, Display ✔ (facoltativo) |
| Subscriptions | `ant/online`, Display ✔ (facoltativo) |
| Publish Buttons | `A massa` → `ant/select` / `0` (facoltativo) |
| Publish Buttons | `Antenna 1` → `ant/select` / `1` … `Antenna 6` → `ant/select` / `6` |
| Publish Buttons | `Auto` → `ant/auto` / `toggle` (facoltativo) |
| Internal AetherSDR Topics | abilitare **`aethersdr/radio/state`** (pubblicazione) |

## Uso quotidiano
- Log in tempo reale: `journalctl -u antenna-server -f`
- Riavvio dopo modifiche al file: `sudo systemctl restart antenna-server`
- Configurazione: `sudo nano /opt/antenna-server/antenna-server.ini`
  (se cambia l'IP della scheda, modifica `host=` e riavvia il servizio)
- Fermare / disattivare: `sudo systemctl disable --now antenna-server`

## Aggiornare il programma
Copia il nuovo `AntennaServer.exe` sul Raspberry e:
```
sudo cp AntennaServer.exe /opt/antenna-server/ && sudo systemctl restart antenna-server
```
(La configurazione esistente non viene toccata, anche rilanciando `install.sh`.)

## Problemi
- `apt` non trova i pacchetti mono: prova `sudo apt-get install -y mono-complete`.
- Nel log `impossibile avviare il broker ... porta occupata`: un altro programma (es. Mosquitto) usa la porta.
- Nel log `rifiutato client ... utente/password errati`: credenziali diverse tra AetherSDR e il file `.ini`.
- `scheda non raggiungibile`: controlla `host=` e che il Raspberry raggiunga la scheda (`ping 192.168.88.100`).
- Nessuna riga `connessione TCP da ...` quando premi On in AetherSDR: IP/porta errati in AetherSDR
  o firewall sul Raspberry (di norma assente su Raspberry Pi OS).

## Nota
Se il server gira sul Raspberry, non serve tenere aperto `AntennaSwitch.exe` sul PC.
Se lo usi lo stesso (pulsanti sul PC), disattiva il suo broker nel suo `.ini` (`mqtt_enabled=0`)
così non c'è confusione su dove si collega AetherSDR.
