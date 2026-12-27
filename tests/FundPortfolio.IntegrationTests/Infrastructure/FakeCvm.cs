using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace FundPortfolio.IntegrationTests.Infrastructure;

/// <summary>Answers like the CVM server: conditional requests, missing files, errors and cut transfers.</summary>
internal sealed class FakeCvm : HttpMessageHandler
{
    private readonly Dictionary<string, byte[]> _files = [];
    private readonly Dictionary<string, Queue<Func<byte[], HttpResponseMessage>>> _problems = [];

    /// <summary>Names of the files sent since the last call to <see cref="ForgetRequests"/>.</summary>
    public List<string> Sent { get; } = [];

    public int NotModifiedAnswers { get; private set; }

    public void Publish(string fileName, byte[] content) => _files[fileName] = content;

    public void Publish(string fileName, string content) => Publish(fileName, Encoding.Latin1.GetBytes(content));

    public void Remove(string fileName) => _files.Remove(fileName);

    public void ForgetRequests()
    {
        Sent.Clear();
        NotModifiedAnswers = 0;
    }

    public void FailNext(string fileName, HttpStatusCode status, int times = 1) =>
        AddProblem(fileName, _ => new HttpResponseMessage(status), times);

    /// <summary>Announces the full size and sends half of it.</summary>
    public void CutNextTransfer(string fileName) => AddProblem(
        fileName,
        content =>
        {
            var half = new ByteArrayContent(content, 0, content.Length / 2);
            half.Headers.ContentLength = content.Length;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = half };
        },
        times: 1);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(Answer(request));

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var fileName = Path.GetFileName(request.RequestUri!.AbsolutePath);
        var content = _files.GetValueOrDefault(fileName);
        if (_problems.TryGetValue(fileName, out var problems) && problems.TryDequeue(out var problem))
        {
            return problem(content ?? []);
        }

        if (content is null)
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        var etag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(content))[..12]}\"");
        if (request.Headers.IfNoneMatch.Contains(etag))
        {
            NotModifiedAnswers++;
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        }

        Sent.Add(fileName);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content), Headers = { ETag = etag } };
    }

    private void AddProblem(string fileName, Func<byte[], HttpResponseMessage> problem, int times)
    {
        if (!_problems.TryGetValue(fileName, out var problems))
        {
            _problems[fileName] = problems = new Queue<Func<byte[], HttpResponseMessage>>();
        }

        for (var time = 0; time < times; time++)
        {
            problems.Enqueue(problem);
        }
    }
}
