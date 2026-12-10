#region Usings
using Xunit;
#endregion

//building a model uses static state (the id counter, the code builder), so tests run one at a time
[assembly: CollectionBehavior(DisableTestParallelization = true)]
