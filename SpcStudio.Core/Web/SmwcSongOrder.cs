using System.ComponentModel;

namespace SpcStudio.Web;

// How SMWCentral orders the songs a search finds: by one field, one way.
public readonly record struct SmwcSongOrder(SmwcSortField Field, ListSortDirection Direction);
