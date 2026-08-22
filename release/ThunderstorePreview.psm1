Set-StrictMode -Version Latest

$script:PreviewModuleRoot = $PSScriptRoot

function Resolve-PreviewPath {
    param([Parameter(Mandatory = $true)][string]$Path)

    if ([System.IO.Path]::IsPathRooted($Path)) {
        return [System.IO.Path]::GetFullPath($Path)
    }
    return [System.IO.Path]::GetFullPath((Join-Path $script:PreviewModuleRoot $Path))
}

function ConvertTo-PreviewRelativeUrl {
    param(
        [Parameter(Mandatory = $true)][string]$FromDirectory,
        [Parameter(Mandatory = $true)][string]$TargetPath,
        [switch]$TargetIsDirectory
    )

    $from = [System.IO.Path]::GetFullPath($FromDirectory).TrimEnd('\', '/') +
        [System.IO.Path]::DirectorySeparatorChar
    $target = [System.IO.Path]::GetFullPath($TargetPath)
    if ($TargetIsDirectory) {
        $target = $target.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    }

    return [Uri]::new($from).MakeRelativeUri([Uri]::new($target)).ToString()
}

function New-ThunderstorePreview {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$ReadmePath,
        [Parameter(Mandatory = $true)][string]$OutputPath,
        [Parameter(Mandatory = $true)][string]$PackageName,
        [Parameter(Mandatory = $true)][string]$PackageDescription,
        [Parameter(Mandatory = $true)][string]$IconPath,
        [Parameter(Mandatory = $true)][string]$RepositorySlug,
        [switch]$Open
    )

    $resolvedReadmePath = Resolve-PreviewPath $ReadmePath
    $resolvedOutputPath = Resolve-PreviewPath $OutputPath
    $resolvedIconPath = Resolve-PreviewPath $IconPath

    if (-not (Test-Path -LiteralPath $resolvedReadmePath -PathType Leaf)) {
        throw "Missing README: $resolvedReadmePath"
    }
    if (-not (Test-Path -LiteralPath $resolvedIconPath -PathType Leaf)) {
        throw "Missing icon: $resolvedIconPath"
    }
    if ($RepositorySlug -notmatch '^[^/]+/[^/]+$') {
        throw "RepositorySlug must use owner/repository form: $RepositorySlug"
    }

    $outputDirectory = Split-Path $resolvedOutputPath -Parent
    if (-not (Test-Path -LiteralPath $outputDirectory -PathType Container)) {
        throw "Missing output directory: $outputDirectory"
    }

    # Reading with .NET avoids the extended properties that Windows PowerShell
    # can add to strings read through the pipeline before ConvertTo-Json.
    $markdown = [System.IO.File]::ReadAllText($resolvedReadmePath)

    # Published readmes use raw.githubusercontent.com URLs. The repositories are
    # private, so local previews rewrite matching URLs to the same files on disk.
    # The Markdown source is never modified.
    $repoRoot = Split-Path $script:PreviewModuleRoot -Parent
    $relativeRepoArguments = @{
        FromDirectory = $outputDirectory
        TargetPath = $repoRoot
        TargetIsDirectory = $true
    }
    $localRepoPrefix = ConvertTo-PreviewRelativeUrl @relativeRepoArguments
    $rawPrefix = 'https://raw\.githubusercontent\.com/' +
        [regex]::Escape($RepositorySlug) + '/[^/]+/'
    $localised = [regex]::Matches($markdown, $rawPrefix).Count
    $markdown = $markdown -replace $rawPrefix, $localRepoPrefix

    $markdownJson = ConvertTo-Json -InputObject $markdown -Compress
    $markdownJson = $markdownJson.Replace('<', '\u003c').Replace('>', '\u003e').Replace('&', '\u0026')

    $iconUrl = ConvertTo-PreviewRelativeUrl -FromDirectory $outputDirectory -TargetPath $resolvedIconPath
    $readmeLabel = ConvertTo-PreviewRelativeUrl -FromDirectory $outputDirectory -TargetPath $resolvedReadmePath
    $encodedPackageName = [System.Net.WebUtility]::HtmlEncode($PackageName)
    $encodedPackageDescription = [System.Net.WebUtility]::HtmlEncode($PackageDescription)
    $encodedIconUrl = [System.Net.WebUtility]::HtmlEncode($iconUrl)
    $encodedReadmeLabel = [System.Net.WebUtility]::HtmlEncode($readmeLabel)

    $template = @'
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Thunderstore preview - __PACKAGE_NAME__</title>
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
    width: 96px;
    height: 96px;
    border-radius: 8px;
    background: #21232d url("__ICON_URL__") center/cover;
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
    overflow-wrap: anywhere;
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
  }
  .markdown code {
    background: #16171f;
    border: 1px solid #34374a;
    border-radius: 4px;
    padding: 1px 6px;
    font-size: 0.9em;
  }
  .markdown pre {
    overflow-x: auto;
    background: #16171f;
    border: 1px solid #34374a;
    border-radius: 6px;
    padding: 14px;
  }
  .markdown pre code { border: 0; padding: 0; }
  .markdown table { border-collapse: collapse; margin: 12px 0; max-width: 100%; }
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
  .media-placeholder {
    margin: 14px 0;
    padding: 34px 20px;
    border: 2px dashed #3d415a;
    border-radius: 6px;
    background: repeating-linear-gradient(45deg, #1a1c25, #1a1c25 12px, #1e2029 12px, #1e2029 24px);
    color: #7f86a3;
    text-align: center;
    font-size: 14px;
  }
  .media-placeholder b { color: #a6adc4; }
  @media (max-width: 640px) {
    .listing-head { align-items: flex-start; }
    .listing-head .icon { width: 72px; height: 72px; flex-basis: 72px; }
    .card {
      margin-top: 16px;
      padding: 20px;
      border-left: 0;
      border-right: 0;
      border-radius: 0;
    }
  }
</style>
</head>
<body>
  <div class="topbar">Local preview of <b>__README_LABEL__</b> &mdash; approximates the <b>Thunderstore</b> listing page. Same-repo images load from disk; missing files show as dashed placeholders.</div>
  <div class="listing-head">
    <div class="icon" role="img" aria-label="__PACKAGE_NAME__ icon"></div>
    <div>
      <h1>__PACKAGE_NAME__</h1>
      <p>__PACKAGE_DESCRIPTION__</p>
    </div>
  </div>
  <div class="card"><div class="markdown" id="content"></div></div>
<script>
  var md = __README_JSON__;
  var el = document.getElementById("content");

  function showRaw(text) {
    var pre = document.createElement("pre");
    pre.style.whiteSpace = "pre-wrap";
    pre.textContent = text;
    el.appendChild(pre);
  }

  if (typeof marked === "undefined") {
    showRaw(md);
  } else {
    try {
      el.innerHTML = marked.parse(md);
      el.querySelectorAll("img").forEach(function (img) {
        function placeholder() {
          if (!img.isConnected) return;
          var div = document.createElement("div");
          var label = document.createElement("b");
          var file = (img.getAttribute("src") || "").split("/").pop();
          div.className = "media-placeholder";
          label.textContent = img.alt || "untitled";
          div.append("Image unavailable - ");
          div.appendChild(label);
          div.appendChild(document.createElement("br"));
          div.append(file);
          img.replaceWith(div);
        }

        img.addEventListener("error", placeholder);
        if (img.complete && img.naturalWidth === 0) placeholder();
      });
    } catch (error) {
      el.innerHTML = "";
      showRaw(md);
    }
  }
</script>
</body>
</html>
'@

    $html = $template.Replace("__PACKAGE_NAME__", $encodedPackageName)
    $html = $html.Replace("__PACKAGE_DESCRIPTION__", $encodedPackageDescription)
    $html = $html.Replace("__ICON_URL__", $encodedIconUrl)
    $html = $html.Replace("__README_LABEL__", $encodedReadmeLabel)
    $html = $html.Replace("__README_JSON__", $markdownJson)

    [System.IO.File]::WriteAllText(
        $resolvedOutputPath,
        $html,
        [System.Text.UTF8Encoding]::new($false)
    )

    Write-Host "Wrote $resolvedOutputPath"
    Write-Host "Rewrote $localised same-repo image URL(s) to local disk paths"

    if ($Open) {
        Start-Process $resolvedOutputPath
    }

    return $resolvedOutputPath
}

Export-ModuleMember -Function New-ThunderstorePreview
