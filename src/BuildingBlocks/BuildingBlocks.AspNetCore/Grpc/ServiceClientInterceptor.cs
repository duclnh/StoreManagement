using Grpc.Core;
using Grpc.Core.Interceptors;

namespace BuildingBlocks.AspNetCore.Grpc
{
    public sealed class ServiceClientInterceptor : Interceptor
    {
        private readonly string _key;

        public ServiceClientInterceptor(string key)
        {
            _key = key;
        }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            TRequest request, ClientInterceptorContext<TRequest, TResponse> context,
            AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        {
            var headers = new Metadata();
            foreach (var entry in context.Options.Headers ?? new Metadata())
            {
                if (entry.Key != "x-service-key")
                {
                    headers.Add(entry);
                }
            }

            headers.Add("x-service-key", _key);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            if (context.Options.Deadline is DateTime existing && existing < deadline)
            {
                deadline = existing;
            }

            var options = context.Options.WithHeaders(headers).WithDeadline(deadline);
            return continuation(request, new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options));
        }
    }
}
