namespace SpcStudio;

// A line of the About box that holds a link: the words before it, the link's words, the page it opens and the words after it.
public sealed record LinkLine(string TextBefore, string LinkText, Uri Source, string TextAfter);
