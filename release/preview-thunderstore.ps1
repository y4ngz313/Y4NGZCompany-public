# Renders release/THUNDERSTORE_README.md in a Thunderstore-styled dark page
# and opens it in the default browser. Re-run after editing the README.
#
#   .\release\preview-thunderstore.ps1

$ErrorActionPreference = "Stop"

$readmePath = Join-Path $PSScriptRoot "THUNDERSTORE_README.md"
if (-not (Test-Path -LiteralPath $readmePath -PathType Leaf)) {
    throw "Missing $readmePath"
}

# Read via .NET so the string has no PS extended properties; PS 5.1's
# ConvertTo-Json serializes a piped Get-Content string as {"value":"..."}.
$markdown = [System.IO.File]::ReadAllText($readmePath)

# Local preview only. The README points images at raw.githubusercontent.com so
# the published Thunderstore listing resolves them. That host returns 404 for
# every path while this repo is private, so same-repo raw URLs are rewritten to
# paths relative to this folder and the assets load straight off disk instead.
# Branch segment is matched loosely so this keeps working if the branch changes.
# The README on disk is never modified - only this in-memory copy.
$rawPrefix = 'https://raw\.githubusercontent\.com/y4ngz313/Y4NGZCompany/[^/]+/'
$localised = [regex]::Matches($markdown, $rawPrefix).Count
$markdown = $markdown -replace $rawPrefix, '../'

$markdownJson = ConvertTo-Json -InputObject $markdown -Compress

$template = @'
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>Thunderstore preview - Y4NGZCompany</title>
<script src="https://cdn.jsdelivr.net/npm/marked@12/marked.min.js"></script>
<style>
  * { box-sizing: border-box; }
  body {
    margin: 0;
    background: #16171f;
    color: #f5f6fa;
    font-family: "Segoe UI", Roboto, Helvetica, Arial, sans-serif;
    line-height: 1.55;
  }
  .topbar {
    background: #1f2b3e;
    border-bottom: 1px solid #2c3e58;
    padding: 10px 24px;
    font-size: 13px;
    color: #8fa3bf;
  }
  .topbar b { color: #f5f6fa; }
  .listing-head {
    max-width: 960px;
    margin: 24px auto 0;
    padding: 0 16px;
    display: flex;
    gap: 20px;
    align-items: center;
  }
  .listing-head .icon {
    width: 96px; height: 96px;
    border-radius: 8px;
    background: #21232d url("icon.png") center/cover;
    border: 1px solid #34374a;
    flex: 0 0 96px;
  }
  .listing-head h1 { margin: 0 0 4px; font-size: 26px; }
  .listing-head p { margin: 0; color: #a6adc4; font-size: 14px; }
  .card {
    max-width: 960px;
    margin: 20px auto 60px;
    background: #21232d;
    border: 1px solid #34374a;
    border-radius: 8px;
    padding: 28px 36px;
  }
  .markdown h1, .markdown h2 {
    border-bottom: 1px solid #34374a;
    padding-bottom: 6px;
  }
  .markdown h1 { font-size: 28px; }
  .markdown h2 { font-size: 22px; margin-top: 34px; }
  .markdown h3 { font-size: 17px; margin-top: 24px; color: #6fd3a4; }
  .markdown a { color: #56c8ff; }
  .markdown blockquote {
    margin: 14px 0;
    padding: 6px 16px;
    border-left: 4px solid #00b976;
    background: #1a1c25;
    color: #c3c9dc;
    font-style: italic;
  }
  .markdown code {
    background: #16171f;
    border: 1px solid #34374a;
    border-radius: 4px;
    padding: 1px 6px;
    font-size: 0.9em;
  }
  .markdown table { border-collapse: collapse; margin: 12px 0; }
  .markdown th, .markdown td {
    border: 1px solid #34374a;
    padding: 6px 14px;
    font-size: 14px;
  }
  .markdown th { background: #1a1c25; }
  .markdown hr { border: none; border-top: 1px solid #34374a; margin: 30px 0; }
  .markdown img {
    max-width: 100%;
    border-radius: 6px;
    display: block;
    margin: 14px 0;
  }
  .gif-placeholder {
    margin: 14px 0;
    padding: 34px 20px;
    border: 2px dashed #3d415a;
    border-radius: 6px;
    background: repeating-linear-gradient(45deg, #1a1c25, #1a1c25 12px, #1e2029 12px, #1e2029 24px);
    color: #7f86a3;
    text-align: center;
    font-size: 14px;
  }
  .gif-placeholder b { color: #a6adc4; }
</style>
</head>
<body>
  <div class="topbar">Local preview &mdash; approximates the <b>Thunderstore</b> listing page. Same-repo images load from disk, not GitHub; slots with no file on disk show as dashed placeholders.</div>
  <div class="listing-head">
    <div class="icon"></div>
    <div>
      <h1>Y4NGZCompany</h1>
      <p>Y4NGZ company-side contracts, ship systems, terminal/shop, CCTV, monitor takeover, and Bundy.</p>
    </div>
  </div>
  <div class="card"><div class="markdown" id="content"></div></div>
<script>
  var md = __README_JSON__;
  if (md && typeof md === "object" && typeof md.value === "string") md = md.value;
  var el = document.getElementById("content");
  function showRaw(text) {
    var pre = document.createElement("pre");
    pre.style.whiteSpace = "pre-wrap";
    pre.textContent = text;
    el.appendChild(pre);
  }
  if (typeof marked === "undefined") {
    showRaw(md);
  } else try {
    el.innerHTML = marked.parse(md);
    el.querySelectorAll("img").forEach(function (img) {
      function placeholder() {
        var div = document.createElement("div");
        div.className = "gif-placeholder";
        var file = (img.getAttribute("src") || "").split("/").pop();
        div.innerHTML = "GIF slot &mdash; <b>" + (img.alt || "untitled") + "</b><br>" + file;
        img.replaceWith(div);
      }
      img.addEventListener("error", placeholder);
      if (img.complete && img.naturalWidth === 0) placeholder();
    });
  } catch (e) {
    el.innerHTML = "";
    showRaw(md);
  }
</script>
</body>
</html>
'@

$html = $template.Replace("__README_JSON__", $markdownJson)
$outPath = Join-Path $PSScriptRoot "preview-thunderstore.html"
$html | Out-File -FilePath $outPath -Encoding utf8
Write-Host "Wrote $outPath"
Write-Host "Rewrote $localised same-repo image URL(s) to local disk paths"
Start-Process $outPath
