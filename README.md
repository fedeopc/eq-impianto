# EQ Impianto

App Windows per tarare l'equalizzazione di un impianto audio con un microfono da misura, pensata per chi non è un fonico: una procedura guidata in 6 passi propone filtri prudenti, li spiega in parole semplici e produce un report di collaudo.

## Cosa fa

- **Misura** con sweep sinusoidale esponenziale (WASAPI, qualsiasi scheda audio o microfono USB come l'UMIK-1), con file di calibrazione del microfono.
- **Qualità di ogni misura**: clipping e rapporto segnale/rumore, con semaforo.
- **Media di più posizioni** e calcolo dei filtri: soprattutto tagli, rinforzi limitati, niente tentativi di riempire i buchi.
- **Profili DSP**: K-array Kommander (8 bande d'uscita, anche shelving), QSC Q-SYS, Bose ControlSpace.
- **Allineamento sub**: ritardo e polarità tra casse e sub, anche con una sola uscita (mute nel DSP durante la pausa).
- **Osservazioni automatiche**: cancellazioni che cambiano con la posizione, bassi che calano naturalmente, tempo di riverbero (RT60) della sala.
- **Export** dei filtri (testo per il DSP, CSV) e **report HTML** da salvare in PDF dal browser.
- Progetti salvati in file `.eqp`, tema chiaro/scuro, impostazioni accanto all'eseguibile (app portatile).

## Requisiti

- Windows 10/11
- Visual Studio 2026 (o SDK .NET 10)
- Pacchetto NuGet: NAudio 2.2.1 (si scarica da solo alla prima compilazione)

## Compilare

Apri `EqImpianto.slnx` in Visual Studio e avvia. Per un unico `EqImpianto.exe` portatile:
tasto destro sul progetto → Pubblica → profilo **Portatile** (cartella `bin\Portatile`).

## Struttura

| Cartella | Contenuto |
|---|---|
| `Dsp/` | FFT, sweep, deconvoluzione, RT60, filtri biquad, ottimizzatore EQ, allineamento sub |
| `Audio/` | ingresso/uscita con NAudio (WASAPI), sweep in sequenza, rumore rosa |
| `Models/` | progetto, misure, filtri, profili DSP |
| `Services/` | salvataggio, calibrazione, export, report, dati di esempio, tema |
| `Controls/` | grafico della risposta in frequenza |
| `ViewModels/` | logica della procedura guidata |

## Note

- I filtri sono calcolati per DSP a 48 kHz.
- Senza microfono si può provare tutto con **Misure → Carica esempio**.
