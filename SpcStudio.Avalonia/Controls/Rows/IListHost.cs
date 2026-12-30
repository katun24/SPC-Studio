using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// What a list of rows standing for a chain entry for entry is editing on one subject - a note's chain or an instrument's: the chain itself and where a write goes.
public interface IListHost<TRow> : IRowHost where TRow : struct, IOffsetRow<TRow>
{
    // The chain the rows show.
    ImmutableArray<TRow> Chain { get; }

    // Writes a chain without recording it, answering whether there was a subject to write it onto.
    bool Write(ImmutableArray<TRow> chain);
}
