using PayLink.Api.Billers;

namespace PayLink.Api.Integrations;

public class BillerAdapterFactory
{
    private readonly IEnumerable<IBillerAdapter> _adapters;

    public BillerAdapterFactory(IEnumerable<IBillerAdapter> adapters)
    {
        _adapters = adapters;
    }

    public IBillerAdapter GetAdapter(Biller biller)
    {
        var adapter = _adapters.FirstOrDefault(a => a.BillerCode == biller.Code);

        if (adapter == null)
            throw new NotSupportedException($"No adapter registered for biller: {biller.Code}");

        return adapter;
    }
}