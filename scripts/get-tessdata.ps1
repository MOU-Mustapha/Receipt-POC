# Downloads the Tesseract "best" models (Arabic + English) into ../tessdata.
$dir = Join-Path $PSScriptRoot '..\tessdata'
New-Item -ItemType Directory -Force $dir | Out-Null
$ProgressPreference = 'SilentlyContinue'
foreach ($lang in 'ara', 'eng') {
    Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/tesseract-ocr/tessdata_best/raw/main/$lang.traineddata" -OutFile (Join-Path $dir "$lang.traineddata")
}
Get-ChildItem $dir
