# Première version LotSizing Avalonia

Le prototype ouvre une instance XML, modifie une quantité dans une série de demande existante, valide les données et enregistre une copie avec le service partagé par WinUI.

Compilation locale :
```powershell
dotnet build LotSizing.Avalonia/LotSizing.Avalonia.csproj -c Release
dotnet run --project LotSizing.Avalonia -c Release
```

Compiler une version autonome en remplaçant le RID par linux-x64, osx-arm64 ou osx-x64 :
```powershell
dotnet publish LotSizing.Avalonia -c Release -r linux-x64 --self-contained true
```

Les archives sont des aperçus portables. Extraire tous les fichiers ensemble. Sur macOS ou Linux, rendre le lanceur exécutable avec chmod +x LotSizing.Avalonia puis lancer ./LotSizing.Avalonia. Aucun installateur natif ni test graphique macOS ou Linux ne fait partie de cet incrément.
