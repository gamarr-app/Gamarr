import moment from 'moment';
import { useMemo } from 'react';
import { useSelector } from 'react-redux';
import AppState from 'App/State/AppState';
import Game from 'Game/Game';
import AgendaEvent from './AgendaEvent';
import styles from './Agenda.css';

interface AgendaGame extends Game {
  sortDate: moment.Moment;
}

function Agenda() {
  const { start, end, items, options } = useSelector(
    (state: AppState) => state.calendar
  );
  const { showDigitalRelease, showPhysicalRelease } = options;

  const events = useMemo(() => {
    const releases = [
      {
        enabled: showDigitalRelease,
        getDate: ({ digitalRelease }: Game) => digitalRelease,
      },
      {
        enabled: showPhysicalRelease,
        getDate: ({ physicalRelease }: Game) => physicalRelease,
      },
    ];

    return items
      .reduce<AgendaGame[]>((acc, item) => {
        const dates = releases
          .filter(({ enabled }) => enabled)
          .map(({ getDate }) => getDate(item))
          .filter((date): date is NonNullable<typeof date> => Boolean(date))
          .map((date) => moment(date))
          .filter((date) => date.isAfter(start) && date.isBefore(end));

        if (dates.length > 0) {
          acc.push({
            ...item,
            sortDate: moment.min(dates),
          });
        }

        return acc;
      }, [])
      .sort(
        (a, b) =>
          a.sortDate.unix() - b.sortDate.unix() ||
          a.sortTitle.localeCompare(b.sortTitle)
      );
  }, [items, start, end, showDigitalRelease, showPhysicalRelease]);

  return (
    <div className={styles.agenda}>
      {events.map((item, index) => {
        const momentDate = moment(item.sortDate);
        const previousItem = events[index - 1];
        const showDate =
          previousItem === undefined ||
          !moment(previousItem.sortDate).isSame(momentDate, 'day');

        return <AgendaEvent key={item.id} showDate={showDate} {...item} />;
      })}
    </div>
  );
}

export default Agenda;
