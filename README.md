# Rollespilsbibliotek

En dansk C#-desktopapp til at finde og se rollespilsbilleder og battle maps på Linux og Windows. Layout og temaer tager udgangspunkt i STL-biblioteket.

## Start

Installér .NET 10 SDK, åbn en terminal i projektmappen, og kør:

```sh
dotnet run --project RollespilsBilledbibliotek.csproj
```

På Linux åbner appen automatisk `~/gdrive/Rollespil/Project X`, hvis mappen findes. Brug **Vælg mappe…** til at vælge en anden rodmappe, f.eks. dit Google Drive-drev på Windows. Appen husker mappen og scanner den ved opstart. Brug **Scan bibliotek**, når der er kommet nye billeder eller mapper.

## Find og se et billede

- Klik på en mappe i træet for at søge i den og dens undermapper. Klik på roden for at søge i hele biblioteket.
- Søg med et eller flere ord fra filnavn, mappesti, tags og noter. Alle søgeord skal findes, og de må gerne stå i forskellige felter. Mappernes tags og noter kan også findes via billederne i deres undermapper.
- Brug indholdsfilteret til kun at se billeder eller mapper. Klik på et resultat for at se en forhåndsvisning. **Vis stort** åbner billedet i et maksimeret vindue. **Åbn original** åbner filen i systemets standardprogram.
- Brug **Ctrl+F** til at gå til søgefeltet. Esc lukker den store billedvisning.

JPG, JPEG, JFIF, PNG, WebP, GIF, BMP, ICO og AVIF indekseres. Visningen afhænger af billedets codec, og animerede billeder vises som stillbilleder. Arkiver, video og PDF indekseres ikke.

## Noter og tags

Vælg et billede eller en mappe, og skriv i felterne **Tags** og **Noter**. Adskil tags med komma. Ændringer gemmes automatisk. Statuslinjen viser resultatet, og **Ctrl+S** gemmer straks.

Data gemmes som JSON i brugerens lokale appdatamappe, normalt `~/.local/share/RollespilsBilledbibliotek` på Linux og `%LOCALAPPDATA%\RollespilsBilledbibliotek` på Windows. Billederne bruges direkte fra deres eksisterende placering. Noter og tags er lokale for den enkelte computer og følger den valgte rodmappe og den relative billed- eller mappesti. Omdøbning eller flytning ændrer stien, og metadata knyttes til den gamle sti. Tag en kopi af appdatamappen, hvis du vil sikkerhedskopiere dine noter.

## Byg en version uden SDK på modtagermaskinen

```sh
dotnet publish RollespilsBilledbibliotek.csproj -c Release -r linux-x64 --self-contained true
dotnet publish RollespilsBilledbibliotek.csproj -c Release -r win-x64 --self-contained true
```

Flyt hele `publish`-mappen under den ønskede platform i `bin/Release/net10.0`. Start `RollespilsBilledbibliotek` på Linux eller `RollespilsBilledbibliotek.exe` på Windows. Linux kræver et understøttet grafisk skrivebordsmiljø med X11 eller XWayland og de almindelige systembiblioteker til Avalonia.

Appen bruger open source-komponenterne [.NET](https://github.com/dotnet/runtime), [Avalonia](https://github.com/AvaloniaUI/Avalonia) og [SkiaSharp](https://github.com/mono/SkiaSharp). Der kræves ingen konto, licensnøgle eller betaling.
# rollespils-billedbibliotek
