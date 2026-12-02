# Commutatore antenne SO9I 6×1 con scheda relè Dingtian

Comanda lo switch d'antenna **SO9I 6×1 Outdoor** con una scheda relè di rete **Dingtian** (8 canali),
al posto del controller originale. Si usa da una finestra su Windows, da **AetherSDR** via MQTT,
oppure da un servizio senza interfaccia su **Raspberry Pi** (vedi `raspberry/LEGGIMI.md`).

## Hardware usato
| Componente | Modello | Note |
|---|---|---|
| Scheda relè | **Dingtian (DTWONDER) DT-R008** – 8 relè, 8 ingressi, Ethernet/Wi-Fi, ESP32 | provata con hardware **V3.6J**, firmware originale **V3.1.6312A** (build 2026/04/13); produttore: [dtwonder.com](https://www.dtwonder.com/) |
| Switch d'antenna | **SO9I Engineering 6×1 Antenna Switch Outdoor** – 1,8–50 MHz, comando 12 V DC su A1…A6 | [pagina prodotto](https://so9i.com/switch_6x1_outdoor_eng/), [manuale](https://so9i.com/manual-6x1-outdoor/) |
| Software radio | **AetherSDR** (FlexRadio) – client MQTT | [MQTT Station Automation](https://docs.aethersdr.com/mqtt-station-automation) |

Il programma usa il **firmware originale** della scheda tramite le sue API HTTP
(`/login.cgi`, `/api/v2/relay.cgi`, `/api/v2/i_mutual_control_send.cgi`, `/relay_cgi.cgi`):
non serve riprogrammarla. Altre schede Dingtian con lo stesso firmware (2/4/16/32 canali) dovrebbero
funzionare, ma non sono state provate.

> Progetto personale, non affiliato a Dingtian/DTWONDER, SO9I Engineering o AetherSDR.
> I marchi appartengono ai rispettivi proprietari. Uso a proprio rischio: vedi *Limiti*.

Funzioni:
- un'antenna alla volta (interblocco fatto dalla scheda)
- **tutte a massa** (nessuna antenna, porte dello switch a massa)
- **blocco in TX**: nessun cambio mentre la radio trasmette (stato da AetherSDR)
- **cambio automatico per banda**, attivabile/disattivabile
- broker MQTT integrato: AetherSDR si collega direttamente, non serve Mosquitto

## Collegamenti
Lo switch vuole **+12 V sul morsetto dell'antenna da selezionare** (A1…A6), ritorno su GND.

```
Alimentatore 12 V (+) ──┬── COM relè 1 ── NO relè 1 ──► A1
                        ├── COM relè 2 ── NO relè 2 ──► A2
                        │   ...                         ...
                        └── COM relè 6 ── NO relè 6 ──► A6
Alimentatore 12 V (–) ─────────────────────────────────► GND
```
Usare i contatti **NO**: a scheda spenta nessuna antenna è selezionata e tutte le porte sono a massa.

## Preparazione della scheda Dingtian (pagina web) – obbligatoria
> ⚠️ **Senza la configurazione *Input Mutual Control* il programma non funziona correttamente:**
> accendendo un'antenna le altre **non** si spengono. Va fatta una sola volta sulla scheda
> (sulla scheda usata per questo progetto è già configurata così).

1. **Input Mutual Control** (menu della pagina web della scheda):
   - *Input Mutual Control* = **Enable**
   - per ogni ingresso **I1…I6**: quando l'ingresso va **ON** → **accendi R*n*** e **spegni tutti gli altri relè**

     | Ingresso | Relè da accendere | Relè da spegnere |
     |---|---|---|
     | I1 | R1 | R2 R3 R4 R5 R6 (R7 R8) |
     | I2 | R2 | R1 R3 R4 R5 R6 (R7 R8) |
     | I3 | R3 | R1 R2 R4 R5 R6 (R7 R8) |
     | I4 | R4 | R1 R2 R3 R5 R6 (R7 R8) |
     | I5 | R5 | R1 R2 R3 R4 R6 (R7 R8) |
     | I6 | R6 | R1 R2 R3 R4 R5 (R7 R8) |
   - i campi *Remote Relay-Board* (IP delle schede remote) non servono e possono restare come sono
   - premere **Save**

   I programmi usano questa tabella tramite il comando "Web Control" (`/api/v2/i_mutual_control_send.cgi`):
   un solo comando accende l'antenna scelta e la scheda spegne da sola le altre.

   **Verifica:** dopo il login nella pagina web, aprire `http://<IP-scheda>/api/v2/i_mutual_control.cgi`;
   per una scheda a 8 relè deve contenere
   `"on_action_on":[[0],[1],[2],[3],[4],[5],...]` e
   `"on_action_off":[[1,2,3,4,5,6,7],[0,2,3,4,5,6,7],...]` (relè numerati da 0).
   Se il programma segnala *"La scheda ha rifiutato il comando (Input Mutual Control abilitato?)"*,
   la funzione è disattivata.
2. **Power Failure Recovery** disattivato: all'accensione tutti i relè restano spenti.
3. Cambiare la password `admin/admin` (e aggiornarla nel file `.ini`); impostare un IP fisso o una prenotazione DHCP.

## File
| File | Contenuto |
|---|---|
| `AntennaSwitch.exe` | programma con finestra (Windows) |
| `AntennaSwitch.ini` | configurazione del programma (creata al primo avvio, chiavi nuove aggiunte da sole) |
| `AntennaSwitch.log` | registro: connessioni MQTT, comandi, cambi RX/TX e banda, errori (max ~1 MB) |
| `raspberry/` | server senza interfaccia per Raspberry Pi + installazione (`LEGGIMI.md`) |
| `*.cs` | sorgenti (vedi *Compilazione*) |

## Uso della finestra
- Riquadri **1…6**: selezionano l'antenna (verde + "IN USO" = attiva). Sotto il nome: relè e bande associate.
- **0 – Tutte a massa**: spegne tutti i relè (azzurro = attivo).
- Indicatori in alto: **Scheda** (online / non raggiungibile), **MQTT** (client collegati), **Radio**
  (RX/TX, frequenza e banda da AetherSDR, rosso in TX). In TX i riquadri sono disattivati.
- Interruttore **Cambio automatico per banda** (bordo giallo + "DOPO IL TX" = antenna in attesa della fine del TX).
- In basso: antenna attiva e ultimo evento (i dettagli completi sono in `AntennaSwitch.log`).
- I riquadri rispondono solo al tasto sinistro; il tasto destro apre il menu (*Impostazioni…*, *Apri il file di log*).

### Impostazioni
Si aprono con il pulsante **⚙ Impostazioni** in alto a destra, con **F2** o dal menu del tasto destro.
| Scheda | Contenuto |
|---|---|
| **Scheda** | IP, utente e password della scheda Dingtian, intervallo di lettura; **Prova connessione** |
| **Antenne** | nomi delle 6 antenne |
| **Bande** | blocco in TX, cambio automatico all'avvio, antenna per ogni banda |
| **MQTT** | broker integrato on/off, indirizzo di ascolto, porta, utente/password, topic |

**💾 Salva e riavvia** (in alto) scrive `AntennaSwitch.ini` e riapre il programma con i nuovi valori
(AetherSDR si ricollega da solo). Il file viene riscritto per intero: eventuali commenti aggiunti a mano si perdono.
Il file `.ini` resta comunque modificabile a mano a programma chiuso.

## Configurazione (`AntennaSwitch.ini`)
| Chiave | Significato |
|---|---|
| `host`, `user`, `pass` | IP e credenziali della scheda Dingtian |
| `poll_ms` | intervallo di lettura dello stato dei relè (ms) |
| `ant1` … `ant6` | nomi delle antenne |
| `mqtt_enabled` | `1` = avvia il broker MQTT integrato |
| `mqtt_listen` | `127.0.0.1` = solo questo PC; `0.0.0.0` = tutta la rete (impostare utente/password e firewall) |
| `mqtt_port`, `mqtt_user`, `mqtt_pass` | porta e credenziali del broker (vuote = nessuna autenticazione) |
| `topic_select`, `topic_selected`, `topic_online` | topic di comando e di stato (vedi sotto) |
| `topic_radio_state` | stato radio di AetherSDR (default `aethersdr/radio/state`) |
| `tx_interlock` | `1` = rifiuta i cambi mentre la radio è in TX |
| `auto_band` | `1` = cambio automatico per banda attivo all'avvio |
| `topic_auto`, `topic_auto_state` | comando e stato dell'automatismo |
| `band_160m` … `band_6m` | antenna (1-6) per ogni banda; `0` = nessun cambio automatico su quella banda |

## Topic MQTT
| Topic | Direzione | Valori |
|---|---|---|
| `ant/select` | verso il programma | `1`…`6` = antenna, `0` = tutte a massa |
| `ant/selected` | dal programma (retained) | nome dell'antenna attiva, `tutte a massa`, `scheda non raggiungibile`; per un momento `… - bloccato in TX` |
| `ant/online` | dal programma (retained) | `online`, `scheda non raggiungibile`, `offline` (alla chiusura) |
| `ant/auto` | verso il programma | `on`, `off`, `toggle` |
| `ant/auto/state` | dal programma (retained) | `on`, `off` |
| `aethersdr/radio/state` | da AetherSDR | JSON con `tx`, `freq` (MHz), `connected`… |

## Configurazione AetherSDR (Settings → MQTT...)
| Scheda | Valore |
|---|---|
| Broker | Host `127.0.0.1` (programma sullo stesso PC) o IP del Raspberry; Port `1883`; utente/password come nel `.ini` |
| Subscriptions | `ant/selected` (Display ✔); facoltativi `ant/online`, `ant/auto/state` (Display ✔) |
| Publish Buttons | `Antenna 1` → `ant/select` / `1` … `Antenna 6` → `ant/select` / `6` |
| Publish Buttons (facoltativi) | `A massa` → `ant/select` / `0`; `Auto` → `ant/auto` / `toggle` |
| Internal AetherSDR Topics | abilitare **`aethersdr/radio/state`** (necessario per blocco in TX e automatismo) |

Poi nell'applet MQTT premere **On**. Nel log devono comparire `connessione TCP da …` e `client connesso`.

## Blocco in TX e cambio automatico: come funzionano
- In TX ogni cambio (pulsanti, MQTT, automatismo, tutte a massa) viene rifiutato.
- L'automatismo scatta **quando cambia la banda**: una scelta manuale dentro la stessa banda resta valida.
  Se la banda cambia in TX, il cambio avviene alla fine del TX. All'attivazione si allinea subito alla banda corrente.
- Se lo stato radio non arriva (topic non abilitato) o AetherSDR si disconnette, lo stato è "sconosciuto":
  i cambi manuali sono consentiti, l'automatismo resta fermo.
- Lo stato dell'automatismo scelto a programma aperto non viene salvato: al riavvio vale `auto_band`.

## Limiti
- Il blocco in TX è **software**: tra l'inizio del TX e la notifica di AetherSDR passano alcune centinaia di ms.
  Non sostituisce un interblocco hardware (TX inhibit / PTT dell'amplificatore) con potenze elevate.
- Si usa la frequenza della slice attiva pubblicata da AetherSDR; con split o più slice potrebbe non essere quella di TX.
- I programmi dipendono dalla tabella *Input Mutual Control* della scheda: se viene modificata, cambia il comportamento.
- Il broker integrato è minimale (MQTT 3.1.1, consegna QoS 0, nessun TLS): adatto alla rete di stazione.

## Compilazione (Windows, .NET Framework 4 già presente)
```
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set COMMON=Settings.cs Bands.cs DingtianBoard.cs MqttBroker.cs AntennaController.cs

%CSC% /codepage:65001 /target:winexe /out:AntennaSwitch.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll AntennaSwitch.cs Theme.cs SettingsForm.cs %COMMON%
%CSC% /codepage:65001 /noconfig /target:exe /out:raspberry\AntennaServer.exe /r:System.dll /r:System.Core.dll AntennaServer.cs %COMMON%
```
Prima di ricompilare chiudere `AntennaSwitch.exe` (il file è in uso).

| Sorgente | Contenuto |
|---|---|
| `AntennaController.cs` | logica condivisa: selezione, blocco in TX, automatismo, tutte a massa, pubblicazioni MQTT |
| `DingtianBoard.cs` | comunicazione HTTP con la scheda (login, stato, selezione, spegnimento relè) |
| `MqttBroker.cs` | broker MQTT minimale |
| `Settings.cs`, `Bands.cs` | configurazione `.ini` e tabella delle bande |
| `AntennaSwitch.cs` | finestra Windows |
| `SettingsForm.cs` | finestra Impostazioni |
| `Theme.cs` | tema scuro e controlli disegnati (riquadri antenna, indicatori, interruttori) |
| `AntennaServer.cs` | server senza interfaccia (Raspberry, Mono) |

## Download
Gli eseguibili già compilati (`AntennaSwitch.exe` per Windows, `AntennaServer.exe` per Raspberry/Mono)
sono allegati alle [Release](https://github.com/iz7xib/so9i-antenna-switch-dingtian/releases).
In alternativa si compilano dai sorgenti (vedi *Compilazione*).

## Licenza
[MIT](LICENSE) © IZ7XIB

## Problemi frequenti
| Sintomo | Causa probabile |
|---|---|
| "MQTT non avviato … porta occupata" | un altro broker (es. Mosquitto) o una seconda copia del programma usa la porta 1883 |
| AetherSDR non si collega, nessuna riga nel log | MQTT non acceso nell'applet, host/porta errati |
| "rifiutato client … utente/password errati" | credenziali diverse tra AetherSDR e `.ini` |
| Riga Radio "stato non ricevuto" | `aethersdr/radio/state` non abilitato in AetherSDR |
| "La scheda ha rifiutato il comando (Input Mutual Control abilitato?)" | tabella Input Mutual Control disattivata sulla scheda |
| "scheda non raggiungibile" | IP errato in `host=` o scheda spenta/fuori rete |
