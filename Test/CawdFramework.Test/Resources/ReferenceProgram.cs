#nullable enable
namespace Reference;

using System;
using System.Collections.Generic;
using System.Threading;

/// <summary>
/// The exception thrown when a journal is closed.
/// </summary>
public class JournalClosedException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JournalClosedException"/> class.
    /// </summary>
    /// <param name="name">The name of the journal.</param>
    public JournalClosedException(string name)
        : base("The journal is closed.")
    {
        Name = name;
    }

    /// <summary>
    /// Gets the name of the journal.
    /// </summary>
    public string Name { get; }
}

/// <summary>
/// A journal of entries, shared between threads.
/// </summary>
public class Journal
{
    private readonly Lock Gate = new();
    private readonly List<string> EntryList = new();
    private bool IsClosed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Journal"/> class.
    /// </summary>
    /// <param name="name">The name of the journal.</param>
    public Journal(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Gets the name of the journal.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Adds an entry, with the prefix of the journal.
    /// </summary>
    /// <param name="text">The text of the entry.</param>
    public void Add(string text)
    {
        lock (Gate)
        {
            if (IsClosed)
                throw new JournalClosedException(Name);

            EntryList.Add($"{Name}: {text}");
        }
    }

    /// <summary>
    /// Adds an entry, and reports whether the journal was open.
    /// </summary>
    /// <param name="text">The text of the entry.</param>
    /// <returns><see langword="true"/> if the entry was added; otherwise, <see langword="false"/>.</returns>
    /// <nothrow/>
    public bool TryAdd(string text)
    {
        try
        {
            Add(text);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Closes the journal.
    /// </summary>
    /// <nothrow/>
    public void Close()
    {
        lock (this)
        {
            IsClosed = true;
        }
    }

    /// <summary>
    /// Gets whether an entry begins with a prefix.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns><see langword="true"/> if an entry begins with <paramref name="prefix"/>; otherwise, <see langword="false"/>.</returns>
    /// <nothrow/>
    public bool HasPrefix(string prefix)
    {
        bool Result = false;

        lock (Gate)
        {
            foreach (string Entry in EntryList)
                if (Entry.Length >= prefix.Length && Entry[..prefix.Length] == prefix)
                    Result = true;
        }

        return Result;
    }

    /// <summary>
    /// Gets the lengths of the entries.
    /// </summary>
    /// <returns>The lengths, in the order of the entries.</returns>
    /// <nothrow/>
    public int[] GetLengths()
    {
        lock (Gate)
        {
            int[] Lengths = new int[EntryList.Count];

            for (int i = 0; i < EntryList.Count && i < Lengths.Length; i++)
                Lengths[i] = EntryList[i].Length;

            return Lengths;
        }
    }

    /// <summary>
    /// Gets the last length of an array, or zero if it is empty.
    /// </summary>
    /// <param name="lengths">The lengths.</param>
    /// <returns>The last length.</returns>
    /// <nothrow/>
    public static int Last(int[] lengths)
        => lengths.Length > 0 ? lengths[^1] : 0;
}
