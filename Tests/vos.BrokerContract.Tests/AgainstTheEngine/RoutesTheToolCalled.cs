using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public sealed class RoutesTheToolCalled(HttpMessageHandler engine) : DelegatingHandler(engine)
{
    private readonly ConcurrentQueue<(string Method, string Path)> _called = new();

    public IReadOnlyList<(string Method, string Path)> Called => _called.ToList();

    public void Forget() => _called.Clear();

    public static bool IsReachedBy(string stated, (string Method, string Path) call)
    {
        var (method, template) = (stated.Split(' ', 2)[0], stated.Split(' ', 2)[1]);
        return method == call.Method
               && new TemplateMatcher(TemplateParser.Parse(template.TrimStart('/')), new RouteValueDictionary())
                   .TryMatch(new PathString(call.Path), new RouteValueDictionary());
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _called.Enqueue((request.Method.Method, request.RequestUri!.AbsolutePath));
        return base.SendAsync(request, cancellationToken);
    }
}
