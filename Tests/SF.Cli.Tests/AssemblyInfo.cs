#region Usings
using Xunit;
#endregion

//the command line writes to the console and reads environment variables, both shared by the whole process, and
//building a model uses static state: tests run one at a time
[assembly: CollectionBehavior(DisableTestParallelization = true)]
