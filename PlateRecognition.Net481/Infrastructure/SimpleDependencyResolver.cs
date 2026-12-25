using System.Web.Http.Dependencies;

namespace PlateRecognition.Net481.Infrastructure;

/// <summary>自宿主使用的轻量依赖解析器，直接返回已构造的单例服务。</summary>
public sealed class SimpleDependencyResolver : IDependencyResolver
{
    private readonly Dictionary<Type, object> _services;

    public SimpleDependencyResolver(params object[] services)
    {
        _services = services.ToDictionary(service => service.GetType());
    }

    public object GetService(Type serviceType)
    {
        if (_services.TryGetValue(serviceType, out var service)) return service;
        if (!serviceType.IsAbstract && !serviceType.IsInterface && typeof(System.Web.Http.Controllers.IHttpController).IsAssignableFrom(serviceType))
        {
            var constructor = serviceType.GetConstructors()
                .OrderByDescending(candidate => candidate.GetParameters().Length)
                .FirstOrDefault(candidate => candidate.GetParameters().All(parameter => _services.ContainsKey(parameter.ParameterType)));
            if (constructor is not null)
            {
                var arguments = constructor.GetParameters().Select(parameter => _services[parameter.ParameterType]).ToArray();
                return constructor.Invoke(arguments);
            }
        }
        return null;
    }

    public IEnumerable<object> GetServices(Type serviceType) => Enumerable.Empty<object>();

    public IDependencyScope BeginScope() => this;

    public void Dispose()
    {
    }
}
