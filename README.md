# Keyhop

Puntatore guidato da tastiera per Windows. Nessuna dipendenza: si compila con il `csc.exe` incluso in Windows.

## Build

```
build.bat
```

Produce `bin\Keyhop.exe`. Al primo avvio crea `bin\keyhop.ini` con la configurazione di default.

## Uso

CapsLock ha due ruoli:

- **tocco** (premi e rilascia da solo) → apre la griglia;
- **tenuto premuto** + un tasto → comando immediato (livello comandi).

`Shift+CapsLock` resta il normale blocco maiuscole.

### Livello comandi (tieni premuto CapsLock)

Premi prima CapsLock, poi gli altri tasti (anche `Shift`/`Ctrl`).

| CapsLock + | Azione |
|---|---|
| `j` / `k` | Scroll giù / su, continuo finché tieni premuto |
| `d` / `u` | Scroll veloce giù / su |
| `h` / `l` | Scroll sinistra / destra |
| `Spazio` | Click sinistro; 2 volte di fila = doppio click, 3 = triplo |
| `Shift` + `Spazio` | Shift+click (estende la selezione) |
| `Invio` | Click destro |
| `v` | Afferra (tiene premuto il pulsante); di nuovo `v` o `Spazio` per rilasciare |
| `y` | Copia (Ctrl+C) |
| `1`-`9` | Click sul segnaposto (durante un trascinamento: ci porta il cursore) |
| `Ctrl` + `0`-`9` | Salva la posizione del cursore nel segnaposto |
| Frecce | Spostamento fine del cursore (con `Shift` passo grande) |

### Selezionare testo e trascinare

- **Una parola**: posiziona il cursore, `CapsLock` + `Spazio Spazio`.
- **Un tratto di testo**: click all'inizio (griglia + `Spazio`), poi griglia sulla fine + `Shift+Spazio`. Poi `CapsLock` + `y` per copiare.
- **Trascinare** (file, card Jira, bordi delle finestre, selezioni): posiziona il cursore, `CapsLock` + `v`, scegli la destinazione con la griglia o un segnaposto (il cursore ci scivola), poi `Spazio` o `CapsLock` + `v` per rilasciare. `Esc` annulla.

Durante il trascinamento in alto compare la striscia "TRASCINAMENTO".

### Griglia (tocco di CapsLock)

| Tasto | Azione |
|---|---|
| `CapsLock` | Chiude la griglia |
| 2 lettere | Colonna + riga: il cursore salta al centro della cella |
| 1 lettera (`qwert asdfg zxcvb`) | Sotto-griglia di precisione dentro la cella |
| Frecce, `h j k l` | Spostamento fine (con `Shift` passo grande) |
| `Spazio` | Click sinistro |
| `Tab` | Doppio click |
| `Invio` | Click destro |
| `.` | Click centrale |
| `ò` | Modalità scroll nel punto del cursore (di nuovo `ò` per chiudere) |
| `Backspace` | Torna indietro di un passo |
| `Esc` | Chiude senza cliccare |

Durante un trascinamento, `Spazio` (o un altro tasto di click) rilascia nel punto scelto.

### Segnaposti nella griglia

A griglia aperta i numeri spostano il cursore senza cliccare:

| Tasto | Azione |
|---|---|
| `Ctrl` + `0`-`9` | Salva la posizione attuale del cursore nel segnaposto |
| `0`-`9` | Salta al segnaposto (poi `Spazio` per cliccare, o una lettera della sotto-griglia per affinare) |

I segnaposti compaiono sulla griglia come pallini numerati e sono salvati in `bin\keyhop.marks`, quindi restano anche dopo il riavvio. Funzionano anche i tasti del tastierino numerico.

### Modalità scroll nella griglia

Lo scroll più comodo è `CapsLock` + `j`/`k`. In alternativa si attiva con `ò` (il tasto a destra della `L`) a griglia aperta, anche dopo aver scelto una cella.
Lo scroll è continuo finché tieni premuto il tasto e accelera dopo un attimo.

| Tasto | Azione |
|---|---|
| `j` / `k` o `↓` / `↑` | Giù / su |
| `d` / `u` | Giù / su veloce |
| `h` / `l` o `←` / `→` | Sinistra / destra |
| `Backspace` | Torna alla griglia |
| `Esc`, `CapsLock`, `ò` | Chiude |

Tenendo premuto `Ctrl`/`Shift`/`Alt` mentre si clicca si ottiene il click modificato (es. `Ctrl+Spazio` = Ctrl+click).

La configurazione viene riletta automaticamente alla successiva apertura della griglia se il file è cambiato. Gli errori finiscono in `bin\keyhop.log`.

## Limiti noti

- Non funziona sopra finestre avviate come amministratore (limitazione UIPI di Windows) né su schermata UAC/blocco.
