using Avalonia.Threading;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The main window's part that offers, once in a song's life, to change its sample group from the default one to the optimized one as an edit uses up the last free ARAM.
public partial class MainWindow
{
    private const int OfferRetryMilliseconds = 150;

    private int? _lastCountedFreeBytes;
    private bool _isNextFreeComparisonSkipped;

    // Tries to make a waiting offer, over and over until nothing is in its way.
    private readonly DispatcherTimer _optimizedGroupOfferTimer = new() { Interval = TimeSpan.FromMilliseconds(OfferRetryMilliseconds) };

    // Whether the song can be offered the optimized group: on the default group, not offered it before, and in an install whose optimized group can be picked.
    private bool CanOfferOptimizedGroup
    {
        get
        {
            var optimizedChoice = new SampleGroupChoice(Song.OptimizedSampleGroup);
            return _song.SampleGroup == Song.DefaultSampleGroup && !_song.IsOptimizedGroupOffered
                && SampleGroupChoicesOfInstall().Contains(optimizedChoice) && SampleGroupPickability([optimizedChoice]).Single();
        }
    }

    // Keeps the next count of the free ARAM from being compared with the last, and drops a waiting offer: what changes it is no edit that uses up ARAM.
    private void SkipNextFreeComparison()
    {
        _isNextFreeComparisonSkipped = true;
        _optimizedGroupOfferTimer.Stop();
    }

    // Takes in the free ARAM a count found, or null where it could not be counted, and has the optimized group offered where it went from some to none
    // since the last count, dropping a waiting offer where there is some again.
    private void FollowFreeBytes(int? countedFreeBytes, bool isComparisonSkipped)
    {
        if (isComparisonSkipped)
        {
            _lastCountedFreeBytes = countedFreeBytes;
            return;
        }

        if (countedFreeBytes is not int freeBytes)
        {
            return;
        }

        bool isLastFreeRoomUsedUp = _lastCountedFreeBytes > 0 && freeBytes <= 0;
        _lastCountedFreeBytes = freeBytes;
        if (freeBytes > 0)
        {
            _optimizedGroupOfferTimer.Stop();
        }
        else if (isLastFreeRoomUsedUp && CanOfferOptimizedGroup)
        {
            _optimizedGroupOfferTimer.Start();
        }
    }

    // Offers to change the song's sample group to the optimized one, once no mouse button is held and no box stands over the window, picking it in the
    // Sample Group drop-down where the answer is yes.
    private async void OfferOptimizedGroupWhenIdle()
    {
        if (PointerButtons.IsAnyHeldNow || OwnedWindows.Count > 0)
        {
            return;
        }

        _optimizedGroupOfferTimer.Stop();
        if (!CanOfferOptimizedGroup)
        {
            return;
        }

        _song.IsOptimizedGroupOffered = true;
        if (await MessageDialog.IsAnsweredYes(this, QuestionsAndNotices.ChangeToOptimizedGroup, WindowTitles.Notices.ChangeSampleGroup))
        {
            SampleGroupBox.SelectedItem = new SampleGroupChoice(Song.OptimizedSampleGroup);
        }
    }
}
