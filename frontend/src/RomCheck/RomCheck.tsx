import { useCallback, useEffect, useMemo, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import * as commandNames from 'Commands/commandNames';
import Alert from 'Components/Alert';
import Label from 'Components/Label';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarButton from 'Components/Page/Toolbar/PageToolbarButton';
import PageToolbarSection from 'Components/Page/Toolbar/PageToolbarSection';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { align, icons, kinds } from 'Helpers/Props';
import { executeCommand } from 'Store/Actions/commandActions';
import createCommandExecutingSelector from 'Store/Selectors/createCommandExecutingSelector';
import createUISettingsSelector from 'Store/Selectors/createUISettingsSelector';
import formatDateTime from 'Utilities/Date/formatDateTime';
import translate from 'Utilities/String/translate';
import RomCheckReport from './RomCheckReport';
import RomCheckRow from './RomCheckRow';
import { romCheckStatuses } from './romCheckStatuses';
import styles from './RomCheck.css';

const PAGE_SIZE = 100;

const columns: Column[] = [
  { name: 'status', label: () => translate('Status'), isVisible: true },
  { name: 'game', label: () => translate('Game'), isVisible: true },
  { name: 'file', label: () => translate('File'), isVisible: true },
  { name: 'details', label: () => translate('Details'), isVisible: true },
];

const filters = [
  { key: 'all', label: () => translate('All'), filters: [] },
  ...romCheckStatuses.map(({ key, label }) => ({
    key,
    label,
    filters: [],
  })),
];

function RomCheck() {
  const dispatch = useDispatch();
  const { data, error, isLoading, refetch } = useApiQuery<RomCheckReport>({
    path: '/romcatalog/verification',
  });
  const isChecking = useSelector(
    useMemo(() => createCommandExecutingSelector(commandNames.CHECK_ROMS), [])
  );
  const { longDateFormat, timeFormat } = useSelector(
    useMemo(() => createUISettingsSelector(), [])
  );
  const wasChecking = usePrevious(isChecking);
  const [filterKey, setFilterKey] = useState('all');
  const [page, setPage] = useState(1);

  useEffect(() => {
    if (wasChecking && !isChecking) {
      refetch();
    }
  }, [isChecking, wasChecking, refetch]);

  const handleCheckPress = useCallback(() => {
    dispatch(executeCommand({ name: commandNames.CHECK_ROMS }));
  }, [dispatch]);

  const handleFilterSelect = useCallback((key: string | number) => {
    setFilterKey(String(key));
    setPage(1);
  }, []);

  const results = useMemo(() => {
    const order = romCheckStatuses.map((s) => s.key);

    return [...(data?.results ?? [])].sort(
      (a, b) =>
        order.indexOf(a.status) - order.indexOf(b.status) ||
        a.relativePath.localeCompare(b.relativePath)
    );
  }, [data]);

  const filtered =
    filterKey === 'all'
      ? results
      : results.filter((result) => result.status === filterKey);

  const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const currentPage = Math.min(page, totalPages);
  const items = filtered.slice(
    (currentPage - 1) * PAGE_SIZE,
    currentPage * PAGE_SIZE
  );

  const handleFirstPagePress = useCallback(() => setPage(1), []);
  const handlePreviousPagePress = useCallback(
    () => setPage(currentPage - 1),
    [currentPage]
  );
  const handleNextPagePress = useCallback(
    () => setPage(currentPage + 1),
    [currentPage]
  );
  const handleLastPagePress = useCallback(
    () => setPage(totalPages),
    [totalPages]
  );

  return (
    <PageContent title={translate('RomCheck')}>
      <PageToolbar>
        <PageToolbarSection>
          <PageToolbarButton
            label={translate('RomCheckStart')}
            iconName={icons.CHECK}
            isSpinning={isChecking}
            onPress={handleCheckPress}
          />
        </PageToolbarSection>

        <PageToolbarSection alignContent={align.RIGHT}>
          <FilterMenu
            alignMenu={align.RIGHT}
            isDisabled={!results.length}
            selectedFilterKey={filterKey}
            filters={filters}
            customFilters={[]}
            onFilterSelect={handleFilterSelect}
          />
        </PageToolbarSection>
      </PageToolbar>

      <PageContentBody>
        {isLoading ? <LoadingIndicator /> : null}

        {error ? (
          <Alert kind={kinds.DANGER}>{translate('RomCheckLoadError')}</Alert>
        ) : null}

        {data && !results.length ? (
          <Alert kind={kinds.INFO}>
            {!data.hasCatalogs && translate('RomCheckNoCatalogs')}
            {data.hasCatalogs &&
              !data.fileCount &&
              translate('RomCheckNoFiles')}
            {data.hasCatalogs &&
              !!data.fileCount &&
              translate('RomCheckNeverRun', { count: data.fileCount })}
          </Alert>
        ) : null}

        {results.length ? (
          <>
            <div className={styles.summary}>
              {romCheckStatuses.map(({ key, label, kind }) => (
                <Label key={key} kind={kind} size="large">
                  {label()}:{' '}
                  {results.filter((result) => result.status === key).length}
                </Label>
              ))}

              <span className={styles.checkedAt}>
                {translate('RomCheckLastChecked', {
                  date: formatDateTime(
                    results[0]!.checkedAt,
                    longDateFormat,
                    timeFormat
                  ),
                })}
              </span>
            </div>

            {filtered.length ? (
              <>
                <Table columns={columns}>
                  <TableBody>
                    {items.map((result) => (
                      <RomCheckRow key={result.id} {...result} />
                    ))}
                  </TableBody>
                </Table>

                <TablePager
                  page={currentPage}
                  totalPages={totalPages}
                  totalRecords={filtered.length}
                  onFirstPagePress={handleFirstPagePress}
                  onPreviousPagePress={handlePreviousPagePress}
                  onNextPagePress={handleNextPagePress}
                  onLastPagePress={handleLastPagePress}
                  onPageSelect={setPage}
                />
              </>
            ) : (
              <Alert kind={kinds.INFO}>
                {translate('RomCheckFilterEmpty')}
              </Alert>
            )}
          </>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default RomCheck;
