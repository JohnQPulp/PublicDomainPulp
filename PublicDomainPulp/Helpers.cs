using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pulp.Pulpifier;

namespace Pulp.PublicDomainPulp;

public readonly record struct VisualNovel(string DirName, Metadata Metadata, byte[] Html, byte[] BrotliHtml);

internal static class Helpers {
	private static readonly string HeaderHtml = ReadResource("snippets.header.html");
	private static readonly string FooterHtml = ReadResource("snippets.footer.html");
	private static readonly string VNControlsHtml = ReadResource("snippets.vn-controls.html");
	private static readonly string VNMenuHtml = ReadResource("snippets.vn-menu.html");
	private static readonly string HomeCss = ReadResource("snippets.home.css");
	private static readonly string VNCss = ReadResource("snippets.vn.css");
	private static readonly string VNJs = ReadResource("snippets.vn.js");
	private static readonly string VNDebugJs = ReadResource("snippets.vn-debug.js");
	private static readonly string VNDebugCss = ReadResource("snippets.vn-debug.css");

	private static string ReadResource(string name)
	{
		Assembly asm = Assembly.GetExecutingAssembly();
		using Stream stream = asm.GetManifestResourceStream("Pulp.PublicDomainPulp." + name);
		using StreamReader reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}

	public static void MapPage(WebApplication app, string route, byte[] page, TimeSpan cacheTime) {
		byte[] compressedPage = Compress(page);
		app.MapGet(route, (HttpContext context) => {
			AppendCacheControl(context, cacheTime);
			if (context.Request.Path.ToString() != route) return Results.Redirect(route, true);
			byte[] html = SelectCompressionAndAppendHeaders(context, page, compressedPage);
			return HtmlResult(html);
		});
	}

	public static IResult HtmlResult(byte[] bytes, int statusCode = 200) {
		return Results.Text(bytes, "text/html; charset=utf-8", statusCode);
	}

	public static void AppendCacheControl(HttpContext context, TimeSpan timespan) {
#if DEBUG
		string path = context.Request.Path.ToString();
		if (!(path.EndsWith(".webp") || path.EndsWith(".avif"))) return;
#endif

		context.Response.Headers.CacheControl = $"public, max-age={(int)timespan.TotalSeconds}, immutable";
	}

	public static byte[] SelectCompressionAndAppendHeaders(HttpContext context, byte[] uncompressed, byte[] compressed) {
		string acceptEncoding = context.Request.Headers.AcceptEncoding.ToString();
		if (acceptEncoding.Contains("br") || acceptEncoding.Contains("*")) {
			context.Response.Headers.ContentEncoding = "br";
			context.Response.Headers.Vary = "Accept-Encoding";
			return compressed;
		}
		return uncompressed;
	}

	public static byte[] BuildContentPage(string html, string? title) {
		StringBuilder sb = BuildHead(title, [HomeCss], []);
		sb.Append(HeaderHtml);
		sb.Append("<div id='content'>");
		sb.Append(html);
		sb.Append("</div>");
		sb.Append(FooterHtml);
		return GetPageBytes(sb);
	}

	public static void AddAboutPageVisualNovel(string baseDirectory, Dictionary<string, VisualNovel> visualNovels) {
		string name = "about";
		string aboutDir = Path.Combine(baseDirectory, "PublicDomainPulp", name);
		string metadataJson = File.ReadAllText(Path.Combine(aboutDir, "metadata.json"));
		Metadata metadata = Metadata.Parse(metadataJson);
		byte[] bytes = BuildVisualNovel(name, aboutDir, metadata);
		visualNovels.Add(name, new(name, metadata, bytes, Compress(bytes)));
	}

	public static byte[] BuildCatalogPage(Dictionary<string, VisualNovel> visualNovels, bool badalog = false) {
		List<VisualNovel> visualNovelList = visualNovels.Values.OrderByDescending(vn => vn.Metadata.PulpDate).Where(vn => vn.Metadata.Warnings.Contains("AI Images") == badalog).ToList();
		StringBuilder html = new();
		html.Append("<p id='myblurb' class='center'>Public Domain Pulp’s visual novel adaptations are all free, unabridged, and dedicated to the public&nbsp;domain.</p>");
		string catalogName = badalog ? "Badalog" : "Catalog";
		html.Append($"<h1 id='catalog-title' class='center'>Visual Novel {catalogName}&nbsp;(<span id='catalog-results'>{visualNovelList.Count}</span>)</h1>");
		html.Append("<div id='catalog-search'><label for='catalog-input'>Search:</label>");
		html.Append("<input id='catalog-input' type='search' placeholder='Title, author, or year' oninput='[...document.querySelectorAll(`.pulpcard`)].forEach(p => p.classList.toggle(`hiddencard`, !p.children[0].innerText.toLowerCase().includes(event.target.value.toLowerCase()))); document.querySelector(`#catalog-results`).innerText = document.querySelectorAll(`.pulpcard:not(.hiddencard)`).length'>");
		html.Append("</div>");
		html.Append("<div id='catalog-container'>");
		int i = 0;
		foreach (VisualNovel pulp in visualNovelList) {
			html.Append("<div class='pulpcard'>");
			html.Append($"<h3><small class='upper'>{pulp.Metadata.PulpDate.Value.ToString("MMM dd, yyyy")}</small><br><i>{pulp.Metadata.Title}</i> ({pulp.Metadata.Year}) by {pulp.Metadata.Author}</h3>");
			string imageExtension = pulp.Metadata.ImageExtension;
			string loading = i < 3 ? "" : "loading='lazy'";
			html.Append($"<img src='/vn/{pulp.DirName}/images/preview.avif' {loading}>");
			html.Append("<div><div>");
			if (pulp.Metadata.Warnings != null) {
				foreach (string warning in pulp.Metadata.Warnings) {
					html.Append($"<h3 class='reediting'>Warning: {warning}</h3>");
				}
			}
			html.Append($"<h3><a href='/vn/{pulp.DirName}'>Read <i>{pulp.Metadata.ShortTitle}: The Visual&nbsp;Novel</i></a> ({pulp.Metadata.Words.ToString("N0")}&nbsp;words)</h3>");
			foreach (string line in pulp.Metadata.Blurb.Split('\n')) {
				html.Append($"<p class='blurb ned'>{BookTag.FormatText(line)}</p>");
			}
			if (pulp.Metadata.Blurb2 != null) {
				foreach (string line in pulp.Metadata.Blurb2.Split('\n')) {
					html.Append($"<p class='blurb ed'>{BookTag.FormatText(line)}</p>");
				}
			}
			html.Append($"<p class='small center'><a href='{pulp.Metadata.Source}'>{pulp.Metadata.SourceName}</a>");
			html.Append($" • {BookTag.CreateBookLink(pulp.Metadata.ShortTitle, false, "Goodreads")}");
			html.Append($" • <a href='{pulp.Metadata.Wikipedia}'>Wikipedia</a>");
			html.Append("</p>");
			html.Append($"<p class='small center'>See the <a href='{pulp.Metadata.Repo}'>JohnQPulp/{pulp.DirName} Github repository</a> for offline downloading and issue tracking.</p>");
			string style = pulp.Metadata.AuthorWidth.HasValue ? $"style='width: {pulp.Metadata.AuthorWidth.Value}%'" : "";
			html.Append($"<img class='ned' src='/vn/{pulp.DirName}/images/c-author.{imageExtension}' {loading} {style}>");
			html.Append($"<img class='ed' src='/vn/{pulp.DirName}/images/c-author-abased.{imageExtension}' loading='lazy' {style}>");
			html.Append("</div></div></div>");
			i++;
		}
		html.Append("</div>");
		return BuildContentPage(html.ToString(), "Visual Novel Catalog");
	}

	public static (Dictionary<string, VisualNovel>, List<Metadata>) BuildVisualNovels(string baseDirectory) {
		Dictionary<string, VisualNovel> visualPulps = new(StringComparer.OrdinalIgnoreCase);
		List<Metadata> upcomings = new List<Metadata>();
		string? pulpDelay = Environment.GetEnvironmentVariable("PULP_VNS");

		foreach (string dir in Directory.GetDirectories(Path.Combine(baseDirectory, "VisualPulps"))) {
			string name = Path.GetFileName(dir);

			string metadataJson = File.ReadAllText(Path.Combine(dir, "metadata.json"));
			Metadata metadata = Metadata.Parse(metadataJson);
			if (metadata.NonStandardSource) throw new Exception("No website support for non-standard sources yet.");

			if (metadata.PulpDate == null) {
				upcomings.Add(metadata);
				continue;
			}
#if DEBUG
			if (pulpDelay == "DELAY") {
				upcomings.Add(metadata);
				visualPulps.Add(name + " (fake)", new(name, metadata, [], []));
				continue;
			}
#endif

			Console.WriteLine($"Pulpifying: {metadata.ShortTitle}");

			byte[] bytes = BuildVisualNovel(name, dir, metadata);

			visualPulps.Add(name, new(name, metadata, bytes, Compress(bytes)));
		}

		return (visualPulps, upcomings);
	}

	internal static byte[] BuildVisualNovel(string name, string dir, Metadata metadata) {
		string rawText = File.ReadAllText(Path.Combine(dir, "book.txt"));
		string pulpText = File.ReadAllText(Path.Combine(dir, "pulp.txt"));

		StringBuilder sb = BuildHead(metadata.VNTitle, [HomeCss, VNCss], [VNJs], $"/vn/{name}/");
		sb.Append(HeaderHtml);
		sb.Append($"<script>window['bookId'] = '{name}';</script>");
		sb.Append("<div id='vn-header' class='smargin'><p><b>To Go Back:</b><br>Click/tap left half of VN<br><span class='nopp'>OR<br>Left arrow key<br>OR<br>Shift+scroll (up)</span></p>");
		sb.Append($"<div id='vn-header-mid'><h1><i>{metadata.ShortTitle}: The Visual&nbsp;Novel</i></h1>");
		sb.Append($"<h4>{metadata.Author} • {metadata.Year} • {metadata.Words:N0} Words</h4>");
		if (!metadata.NonStandardSource) {
			sb.Append($"<h4><a href='{metadata.Repo}'>Github</a>");
			sb.Append($" • {BookTag.CreateBookLink(metadata.ShortTitle, false, "Goodreads")}");
			sb.Append($" • <a href='{metadata.Wikipedia}'>Wikipedia</a>");
			sb.Append($"</h4><small>(This visual novel's text is unmodified from its original <a href='{metadata.Source}'>{metadata.SourceName} .epub source</a>.)</small>");
		}
		sb.Append("</div>");
		sb.Append("<p><b>To Advance:</b><br>Click/tap right half of VN<br><span class='nopp'>OR<br>Right arrow key<br>OR<br>Shift+scroll (down)</span></p></div>");
		sb.Append("<main>");
		if (!metadata.NonStandardSource) {
			List<string> editorLinks = new();
			foreach (Match match in Regex.Matches(pulpText, @"<book>(.*?)(\|.*?)?</book>")) {
				editorLinks.Add(BookTag.CreateBookLink(match.Groups[1].Value, true));
			}
			sb.Append(VNMenuHtml.Replace("<!--LINKS2-->", string.Join("</li><li>", BookTag.GetAuthorLinks(metadata.Author))).Replace("<!--LINKS-->", string.Join("</li><li>", editorLinks)));
		}
		sb.Append(VNControlsHtml);
		sb.Append("<div id='appwrapper'>");
		sb.Append(Compiler.BuildHtml(rawText, pulpText, out Dictionary<string, ImageMetadata> files, metadata.ImageExtension));
		sb.Append("</div>");
#if DEBUG
		if (metadata.PulpDate != null) {
			foreach (KeyValuePair<string, ImageMetadata> kvp in files) {
				string file = $"{kvp.Key}.{metadata.ImageExtension}";
				if (!File.Exists(Path.Combine(dir, "images", file))) throw new Exception($"Missing image: {file}");
			}
		}
		sb.Append("<script>expressions={");
		Regex expressionRegex = new Regex(@"^(c-[^-]+(-a[^-]+)?((-x[^-]+)+)?)(-e[^-]+)?(-s?[123]?)?$");
		Dictionary<string, List<string>> expressionDict = new();
		foreach (string file in Directory.GetFiles(Path.Combine(dir, "images"))) {
			string key = Path.GetFileNameWithoutExtension(file);
			Match expressionMatch = expressionRegex.Match(key);
			if (expressionMatch.Success) {
				string expressionKey = expressionMatch.Groups[1].Value;
				if (!expressionDict.TryGetValue(expressionKey, out List<string> expressionList)) {
					expressionDict[expressionKey] = expressionList = new List<string>();
				}
				expressionList.Add(key);
			}
		}
		foreach (KeyValuePair<string, List<string>> kvp in expressionDict) {
			kvp.Value.Sort();
			sb.Append($"'{kvp.Key}':['{string.Join("','", kvp.Value)}'],");
		}
		sb.AppendLine("};");
		sb.AppendLine(VNDebugJs);
		if (metadata.PulpDate == null) {
			sb.AppendLine("skipTimeout=true;");
		}
		sb.Append("</script>");
		sb.AppendLine($"<style>\n{VNDebugCss}\n</style>");
		sb.Append("<div id='dummy'></div>");
#endif
		sb.Append("</main>");
		sb.Append(FooterHtml);

		return GetPageBytes(sb);
	}

	private static StringBuilder BuildHead(string? title, string[] styles, string[] scripts, string? baseHref = null) {
		StringBuilder sb = new();
		sb.Append("<!DOCTYPE html>");
		sb.Append("<html>");
		sb.Append("<head>");
		string fullTitle = title == null ? "Public Domain Pulp: Classic Literature as Visual Novels, Free and Unabridged" : (title + " | Public Domain Pulp");
		sb.Append("<title>" + fullTitle + "</title>");
		if (baseHref != null) {
			sb.Append($"<base href='{baseHref}'>");
		}
		sb.Append("<link rel='icon' type='image/x-icon' href='/assets/favicon.ico'>");
		sb.Append("<link rel='icon' type='image/png' href='/assets/icon-170.png' sizes='170x170'>");
		sb.Append("<meta name='viewport' content='width=device-width, initial-scale=1.0'>");
		foreach (string style in styles) {
			sb.Append("<style>");
			sb.Append(style);
			sb.Append("</style>");
		}
		foreach (string script in scripts) {
			sb.Append("<script>");
			sb.Append(script);
			sb.Append("</script>");
		}
		sb.Append("</head>");
		sb.Append("<body>");
		return sb;
	}

	private static byte[] GetPageBytes(StringBuilder sb) {
		sb.Append("</body></html>");
		return Encoding.UTF8.GetBytes(sb.ToString());
	}

	private static byte[] Compress(byte[] input)
	{
		using MemoryStream output = new();
		using (BrotliStream brotli = new(output, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			brotli.Write(input, 0, input.Length);
		}
		return output.ToArray();
	}
}