<#
    Cinechive - Kod birleştirme scripti
    -----------------------------------
    Proje klasöründeki tüm .cs ve .cshtml dosyalarını (bin, obj ve .vs hariç) bulur,
    her birinin başına dosya yolu başlığı koyarak tek bir "tum_kodlar.txt" dosyasına yazar.
    Çıktı Word raporunun 3. başlığına ("Kodlama") yapıştırılmak içindir.

    Sıralama: Model -> ViewModel -> Controller -> Admin Controller -> View -> Admin View -> diğer
    (Data, Services, Program.cs). Böylece rapor "Model, View, Controller" düzenini izler.

    Kullanım (PowerShell'de proje klasöründe):
        powershell -ExecutionPolicy Bypass -File .\kod_birlestir.ps1
    İsteğe bağlı parametreler:
        -ProjeKlasoru "C:\...\Cinechive"   -Cikti "C:\...\tum_kodlar.txt"
#>
param(
    [string]$ProjeKlasoru = $PSScriptRoot,
    [string]$Cikti = ""
)

if ([string]::IsNullOrWhiteSpace($ProjeKlasoru)) { $ProjeKlasoru = (Get-Location).Path }
$ProjeKlasoru = (Resolve-Path $ProjeKlasoru).Path.TrimEnd('\')
if ([string]::IsNullOrWhiteSpace($Cikti)) { $Cikti = Join-Path $ProjeKlasoru "tum_kodlar.txt" }

# Dosya yoluna göre rapor bölümü (sıralama önceliği)
function Get-Bolum([string]$yol) {
    if ($yol -like "Models\*")                    { return 1 }
    if ($yol -like "ViewModels\*")                { return 2 }
    if ($yol -like "Controllers\*")               { return 3 }
    if ($yol -like "Areas\Admin\Controllers\*")   { return 4 }
    if ($yol -like "Views\*")                     { return 5 }
    if ($yol -like "Areas\Admin\Views\*")         { return 6 }
    if ($yol -like "Data\*")                      { return 7 }
    if ($yol -like "Services\*")                  { return 8 }
    return 9
}
$bolumAdlari = @{
    1 = "MODELLER (Models)"; 2 = "VIEW MODELLER (ViewModels)"; 3 = "CONTROLLER'LAR (Kullanıcı tarafı)";
    4 = "CONTROLLER'LAR (Admin Area)"; 5 = "VIEW'LAR (Kullanıcı tarafı)"; 6 = "VIEW'LAR (Admin Area)";
    7 = "VERİ ERİŞİM KATMANI (Data - ADO.NET Repository)"; 8 = "SERVİSLER (Services)"; 9 = "DİĞER (Program.cs vb.)"
}

$dosyalar = Get-ChildItem -Path $ProjeKlasoru -Recurse -File |
    Where-Object { $_.Extension -in @(".cs", ".cshtml") } |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|\.vs)\\' } |
    ForEach-Object {
        $goreli = $_.FullName.Substring($ProjeKlasoru.Length).TrimStart('\')
        [PSCustomObject]@{ Dosya = $_; Goreli = $goreli; Bolum = (Get-Bolum $goreli) }
    } |
    Sort-Object Bolum, Goreli

$utf8 = New-Object System.Text.UTF8Encoding($false)
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("CINECHIVE - TÜM KAYNAK KODLAR (Model / View / Controller)")
[void]$sb.AppendLine("Oluşturulma: " + (Get-Date -Format "dd.MM.yyyy HH:mm") + "   Dosya sayısı: " + $dosyalar.Count)
[void]$sb.AppendLine("")

$sonBolum = 0
foreach ($d in $dosyalar) {
    if ($d.Bolum -ne $sonBolum) {
        [void]$sb.AppendLine("")
        [void]$sb.AppendLine("#" * 80)
        [void]$sb.AppendLine("#  " + $bolumAdlari[$d.Bolum])
        [void]$sb.AppendLine("#" * 80)
        $sonBolum = $d.Bolum
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("=" * 80)
    [void]$sb.AppendLine("DOSYA: " + $d.Goreli)
    [void]$sb.AppendLine("=" * 80)
    $icerik = [System.IO.File]::ReadAllText($d.Dosya.FullName, $utf8)
    [void]$sb.AppendLine($icerik.TrimEnd())
}

# Word'e yapıştırırken Türkçe karakterler bozulmasın diye UTF-8 (BOM'lu) yazılır
[System.IO.File]::WriteAllText($Cikti, $sb.ToString(), (New-Object System.Text.UTF8Encoding($true)))
Write-Host ("{0} dosya birleştirildi -> {1}" -f $dosyalar.Count, $Cikti)
