namespace Crawler.Pipeline.Logic;

// DIP / Protected Variations: logiklaget ejer interfacet, datalaget bestemmer, hvordan rådata gemmes.
public interface IResultStore
{
    void Save(RunResult result);
}
