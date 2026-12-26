using Xunit.Sdk;
using Xunit.v3;

// The fake clock advances once background work is done, which takes knowing whose work it is.
[assembly: Parallelization(Mode = ParallelMode.None)]
