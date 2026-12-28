import translate from 'Utilities/String/translate';

// The accessible names of the calendar's previous and next buttons.
function getNavigationLabels(view: string) {
  if (view === 'month') {
    return {
      previous: translate('CalendarGoToPreviousMonth'),
      next: translate('CalendarGoToNextMonth'),
    };
  }

  if (view === 'week') {
    return {
      previous: translate('CalendarGoToPreviousWeek'),
      next: translate('CalendarGoToNextWeek'),
    };
  }

  if (view === 'day') {
    return {
      previous: translate('CalendarGoToPreviousDay'),
      next: translate('CalendarGoToNextDay'),
    };
  }

  return {
    previous: translate('CalendarGoToPreviousRange'),
    next: translate('CalendarGoToNextRange'),
  };
}

export default getNavigationLabels;
