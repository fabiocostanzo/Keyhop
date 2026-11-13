# Keyhop

Puntatore guidato da tastiera per Windows. Nessuna dipendenza: si compila con il `csc.exe` incluso in Windows.

## Build

```
build.bat
```

Produce `bin\Keyhop.exe`. Al primo avvio crea `bin\keyhop.ini` con la configurazione di default.

## Uso

| Tasto | Azione |
|---|---|
| `CapsLock` | Apre / chiude la griglia (`Shift+CapsLock` = blocco maiuscole normale) |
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

### Segnaposti

A griglia aperta:

| Tasto | Azione |
|---|---|
| `Ctrl` + `0`-`9` | Salva la posizione attuale del cursore nel segnaposto |
| `0`-`9` | Salta al segnaposto (poi `Spazio` per cliccare, o una lettera della sotto-griglia per affinare) |

I segnaposti compaiono sulla griglia come pallini numerati e sono salvati in `bin\keyhop.marks`, quindi restano anche dopo il riavvio. Funzionano anche i tasti del tastierino numerico.

### Modalità scroll

Si attiva con `ò` (il tasto a destra della `L`) a griglia aperta, anche dopo aver scelto una cella.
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
