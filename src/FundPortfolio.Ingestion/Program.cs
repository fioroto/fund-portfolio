using FundPortfolio.Ingestion;

const int Success = 0;
const int Failure = 1;
const int WrongUsage = 64;

var command = args.FirstOrDefault();
if (!IngestionApplication.IsKnown(command))
{
    await Console.Error.WriteLineAsync(IngestionApplication.Usage);
    return WrongUsage;
}

using var host = IngestionApplication.CreateBuilder(args).Build();
return await IngestionApplication.RunAsync(host, command!) ? Success : Failure;
