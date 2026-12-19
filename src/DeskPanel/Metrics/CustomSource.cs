using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace DeskPanel;

public sealed class CustomSource
{
    public string Id { get; set; } = "custom:" + Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Method { get; set; } = "GET";
    public string Body { get; set; } = "{}";
    public string Header { get; set; } = "Authorization";
    public string Token { get; set; } = "";
    public string ValuePath { get; set; } = "data.balance";
    public string Total { get; set; } = "";
    public string Unit { get; set; } = "";
    public bool Used { get; set; }

    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 1024 * 1024 };

    internal string Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) return "请填写名称";
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo)
            || !(uri.Scheme == "https" || (uri.IsLoopback && uri.Scheme == "http")))
            return "请使用 HTTPS 或本机 HTTP 地址";
        if (string.IsNullOrWhiteSpace(ValuePath)) return "请填写数值路径";
        if (!string.IsNullOrEmpty(Token) && (string.IsNullOrWhiteSpace(Header)
            || !Header.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') || Token.Contains('\r') || Token.Contains('\n')
            || Header.Equals("Host", StringComparison.OrdinalIgnoreCase))) return "请求头无效";
        if (Method == "POST")
        {
            try { using var json = JsonDocument.Parse(Body ?? ""); }
            catch (JsonException) { return "请求体需要合法 JSON"; }
        }
        return null;
    }

    internal record Reading(string Text, double? Ratio, string Error = null);
    internal Reading Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        decimal Number(string path)
        {
            var node = doc.RootElement;
            foreach (var key in path.TrimStart('$').Replace("[", ".").Replace("]", "")
                .Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var next)) node = next;
                else if (node.ValueKind == JsonValueKind.Array && int.TryParse(key, out var i) && i >= 0 && i < node.GetArrayLength()) node = node[i];
                else throw new FormatException();
            }
            if (!decimal.TryParse(node.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                throw new FormatException();
            return n;
        }

        decimal amount = Number(ValuePath);
        string text = (Used ? "已用 " : "剩余 ") + amount.ToString("0.######");
        double? ratio = null;
        if (!string.IsNullOrWhiteSpace(Total))
        {
            decimal total = decimal.TryParse(Total, NumberStyles.Float, CultureInfo.InvariantCulture, out var fixedTotal)
                ? fixedTotal : Number(Total);
            if (total <= 0) return new("--", null, "总额必须大于零");
            text += " / " + total.ToString("0.######");
            ratio = Math.Clamp((double)amount / (double)total, 0, 1);
        }
        return new((text + " " + Unit).Trim(), ratio);
    }

    internal async Task<Reading> FetchAsync(CancellationToken cancel)
    {
        try
        {
            if (Validate() is string error) return new("--", null, error);
            using var request = new HttpRequestMessage(Method == "POST" ? HttpMethod.Post : HttpMethod.Get, Url);
            if (Method == "POST") request.Content = new StringContent(Body, Encoding.UTF8, "application/json");
            if (!string.IsNullOrWhiteSpace(Token))
            {
                string prefix = Header.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
                    && !Token.Contains(' ') ? "Bearer " : "";
                request.Headers.Add(Header, prefix + Token);
            }
            using var response = await Client.SendAsync(request, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return new("--", null, $"HTTP {(int)response.StatusCode}");
            return Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { return new("--", null, "请求超时"); }
        catch (FormatException) { return new("--", null, "请检查请求头和数值路径"); }
        catch (JsonException) { return new("--", null, "响应不是有效 JSON"); }
        catch (Exception) { return new("--", null, "请求失败"); }
    }
}