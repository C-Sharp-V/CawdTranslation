using NUnit.Framework;

// Most tests wait for Dafny. A test that changes the state of the process, such as an environment variable, is marked with NonParallelizable.
[assembly: Parallelizable(ParallelScope.All)]

// Dafny uses several cores, and a proof can exceed its time limit on a busy machine. The NumberOfTestWorkers setting of NUnit replaces this value.
[assembly: LevelOfParallelism(8)]
