import { useMemo } from 'react';
import { useSelector } from 'react-redux';
import AppState from 'App/State/AppState';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItemDescription from 'Components/DescriptionList/DescriptionListItemDescription';
import DescriptionListItemTitle from 'Components/DescriptionList/DescriptionListItemTitle';
import FieldSet from 'Components/FieldSet';
import Link from 'Components/Link/Link';
import { buildReportProblemUrl } from 'Utilities/Report/reportProblem';
import translate from 'Utilities/String/translate';

function MoreInfo() {
  const status = useSelector((state: AppState) => state.system.status.item);
  const reportProblemUrl = useMemo(
    () => buildReportProblemUrl(status),
    [status]
  );

  return (
    <FieldSet legend={translate('MoreInfo')}>
      <DescriptionList>
        <DescriptionListItemTitle>
          {translate('HomePage')}
        </DescriptionListItemTitle>
        <DescriptionListItemDescription>
          <Link to="https://github.com/gamarr-app/Gamarr">
            github.com/gamarr-app/Gamarr
          </Link>
        </DescriptionListItemDescription>

        <DescriptionListItemTitle>{translate('Wiki')}</DescriptionListItemTitle>
        <DescriptionListItemDescription>
          <Link to="https://github.com/gamarr-app/Gamarr/wiki">
            github.com/gamarr-app/Gamarr/wiki
          </Link>
        </DescriptionListItemDescription>

        <DescriptionListItemTitle>
          {translate('Source')}
        </DescriptionListItemTitle>
        <DescriptionListItemDescription>
          <Link to="https://github.com/gamarr-app/Gamarr">
            github.com/gamarr-app/Gamarr
          </Link>
        </DescriptionListItemDescription>

        <DescriptionListItemTitle>
          {translate('FeatureRequests')}
        </DescriptionListItemTitle>
        <DescriptionListItemDescription>
          <Link to="https://github.com/gamarr-app/Gamarr/issues">
            github.com/gamarr-app/Gamarr/issues
          </Link>
        </DescriptionListItemDescription>

        <DescriptionListItemTitle>
          {translate('ReportAProblem')}
        </DescriptionListItemTitle>
        <DescriptionListItemDescription>
          <Link to={reportProblemUrl}>
            {translate('ReportAProblemOnGitHub')}
          </Link>
        </DescriptionListItemDescription>
      </DescriptionList>
    </FieldSet>
  );
}

export default MoreInfo;
