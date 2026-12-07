using System.Net;
using System.Text;

namespace Fonoteca.Insights.Tests;

/// <summary>Every service the module asks, answering from a table of what a test says they say.</summary>
internal sealed class FakeServices : HttpMessageHandler
{
    private readonly List<(string Start, HttpStatusCode Status, string Body)> _answers = [];

    /// <summary>Each address asked, in order.</summary>
    public List<Uri> Asked { get; } = [];

    /// <summary>The User-Agent of each ask.</summary>
    public List<string> Agents { get; } = [];

    /// <summary>Answers any address that starts so with <paramref name="body"/>; what is said last wins.</summary>
    public FakeServices Says(string addressStart, string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        _answers.Add((addressStart, status, body));
        return this;
    }

    public HttpClient Client()
    {
        var client = new HttpClient(this);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Fonoteca/1");
        return client;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Asked.Add(request.RequestUri!);
        Agents.Add(request.Headers.UserAgent.ToString());
        var address = request.RequestUri!.ToString();
        var answer = _answers.LastOrDefault(known => address.StartsWith(known.Start, StringComparison.Ordinal));
        return Task.FromResult(new HttpResponseMessage(answer.Start is null ? HttpStatusCode.NotFound : answer.Status)
        {
            Content = new StringContent(answer.Body ?? "", Encoding.UTF8, "application/json"),
        });
    }
}
