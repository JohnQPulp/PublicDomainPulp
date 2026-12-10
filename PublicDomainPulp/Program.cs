using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;
using Pulp.PublicDomainPulp;
using Pulp.Pulpifier;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => {
	options.AddServerHeader = false;
});
WebApplication app = builder.Build();

string baseDirectory = Directory.GetCurrentDirectory().Substring(0, Directory.GetCurrentDirectory().IndexOf("/PublicDomainPulp/", StringComparison.Ordinal)) + "/PublicDomainPulp";
(Dictionary<string, VisualNovel> visualPulps, List<Metadata> upcomings) = Helpers.BuildVisualNovels(baseDirectory);
Dictionary<string, BlogPage> blogPages = Helpers.BuildBlogPages(baseDirectory);

app.Use(async (HttpContext context, RequestDelegate next) => {
	context.Response.Headers[HeaderNames.CacheControl] = "no-store";
	context.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";

	await next(context);

	Debug.Assert(context.Response.Headers[HeaderNames.XContentTypeOptions] == "nosniff");

	Debug.Assert(context.Response.Headers.ContainsKey(HeaderNames.CacheControl));
	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.ETag));
	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.LastModified));
	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.Expires));
	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.Pragma));

	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.Server));
	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.XPoweredBy));

	Debug.Assert(context.Response.StatusCode != 200 || context.Response.ContentLength == 0 || context.Response.Headers.ContainsKey(HeaderNames.ContentType));

	Debug.Assert(!context.Response.Headers.ContainsKey(HeaderNames.ContentEncoding) || context.Response.Headers.Vary == "Accept-Encoding");
});

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
	ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseStaticFiles(new StaticFileOptions
{
	FileProvider = new PhysicalFileProvider(Path.Combine(baseDirectory, "PublicDomainPulp", "assets")),
	RequestPath = "/assets",
	ContentTypeProvider = new FileExtensionContentTypeProvider {
		Mappings = {
			[".css"] = "text/css; charset=utf-8",
			[".js"] = "application/javascript; charset=utf-8"
		}
	},
	OnPrepareResponse = ctx => {
		HttpResponse res = ctx.Context.Response;
		res.Headers.Remove(HeaderNames.ETag);
		res.Headers.Remove(HeaderNames.LastModified);
		Helpers.AppendCacheControl(ctx.Context, TimeSpan.FromDays(7));
	}
});

app.UseStaticFiles(new StaticFileOptions
{
	FileProvider = new PhysicalFileProvider(Path.Combine(baseDirectory, "CreativeCommonsContent", "images")),
	RequestPath = "/images",
	OnPrepareResponse = ctx => {
		HttpResponse res = ctx.Context.Response;
		res.Headers.Remove(HeaderNames.ETag);
		res.Headers.Remove(HeaderNames.LastModified);
		Helpers.AppendCacheControl(ctx.Context, TimeSpan.FromDays(30));
	}
});

Helpers.MapPage(app, "/", Helpers.BuildCatalogPage(visualPulps), TimeSpan.FromHours(1));
Helpers.MapPage(app, "/badalog", Helpers.BuildCatalogPage(visualPulps, true), TimeSpan.FromHours(1));
Helpers.MapPage(app, "/about", Helpers.BuildAboutPage(baseDirectory), TimeSpan.FromDays(1));
Helpers.MapPage(app, "/contact", Helpers.BuildContactPage(baseDirectory), TimeSpan.FromDays(1));
Helpers.MapPage(app, "/blog", Helpers.BuildBlogsPage(baseDirectory, blogPages), TimeSpan.FromHours(1));
Helpers.MapPage(app, "/upcoming", Helpers.BuildUpcomingsPage(baseDirectory, upcomings), TimeSpan.FromHours(1));

byte[] notFoundHtml = Helpers.BuildContentPage("<h2 class='center'>404 Not Found</h2>", "404 Not Found");
app.MapGet("/blog/{date:regex(\\d{{4}}-\\d{{2}}-\\d{{2}})}", (string date, HttpContext context) => {
	if (!blogPages.TryGetValue(date, out BlogPage blogPage)) {
		return Helpers.HtmlResult(notFoundHtml, 404);
	}

	Helpers.AppendCacheControl(context, TimeSpan.FromDays(7));

	string path = $"/blog/{date}";
	if (context.Request.Path.ToString() != path) return Results.Redirect(path, true);

	byte[] html = Helpers.SelectCompressionAndAppendHeaders(context, blogPage.Html, blogPage.BrotliHtml);
	return Helpers.HtmlResult(html);
});

#if DEBUG
app.MapGet("/blog/{draft}", (string draft) => {
	string file = Path.Combine(baseDirectory, "CreativeCommonsContent", "blog", draft + ".html");
	if (!File.Exists(file)) {
		return Helpers.HtmlResult(notFoundHtml, 404);
	}
	return Helpers.HtmlResult(Helpers.BuildBlogPage(BookTag.FormatText(File.ReadAllText(file)), draft));
});
#endif

app.MapGet("/vn/{book:regex(^[A-Za-z0-9]{{1,100}}$)}", (string book, HttpContext context) => {
	if (!visualPulps.TryGetValue(book, out VisualNovel pulp)) {
#if DEBUG
		try {
			Metadata? metadata = upcomings.FirstOrDefault(m => m.Repo.Substring(m.Repo.LastIndexOf('/') + 1) == book);
			if (metadata != null) {
				string dir = Path.Combine(baseDirectory, "VisualPulps", book);
				return Helpers.HtmlResult(Helpers.BuildVisualNovel(book, dir, metadata));
			}
		} catch (Exception e) {
			return Helpers.HtmlResult(Helpers.BuildContentPage($"<pre>{e}</pre>", "DEBUG OOPS"));
		}
#endif

		return Helpers.HtmlResult(notFoundHtml, 404);
	}

	Helpers.AppendCacheControl(context, TimeSpan.FromDays(7));

	string path = $"/vn/{pulp.DirName}";
	if (context.Request.Path.ToString() != path) return Results.Redirect(path + context.Request.QueryString, true);

	byte[] html = Helpers.SelectCompressionAndAppendHeaders(context, pulp.Html, pulp.BrotliHtml);
	return Helpers.HtmlResult(html);
});

app.MapGet("/vn/{book:regex(^[A-Za-z0-9]{{1,100}}$)}/images/{image:regex(^[a-z0-9-]{{1,100}}\\.(webp)|(avif)$)}", async (string book, string image, HttpContext context) => {
	string? dirName = null;
#if DEBUG
	if (upcomings.FirstOrDefault(m => m.Repo.Substring(m.Repo.LastIndexOf('/') + 1) == book) != null) {
		dirName = book;
	}
#endif
	if (visualPulps.TryGetValue(book, out VisualNovel pulp)) {
		dirName = pulp.DirName;
	}
	if (dirName != null) {
		string path = $"/vn/{dirName}/images/{image}";
		string imagePath = Path.Combine(baseDirectory, "VisualPulps", dirName, "images", image);

		try {
			context.Response.StatusCode = 200;
			context.Response.ContentType = image.EndsWith('p') ? "image/webp" : "image/avif";
			Helpers.AppendCacheControl(context, TimeSpan.FromDays(30));

			if (context.Request.Path.ToString() != path) return Results.Redirect(path, true);

			await context.Response.SendFileAsync(imagePath);
			return Results.Empty;
		} catch (FileNotFoundException) { }
	}

	context.Response.StatusCode = 404;
	context.Response.Headers[HeaderNames.CacheControl] = "no-store";
	return Results.Empty;
});

app.MapFallback((HttpContext context) => {
	if (HttpMethods.IsGet(context.Request.Method)) {
		return Helpers.HtmlResult(notFoundHtml, 404);
	}
	return Results.NotFound();
});

app.Run();