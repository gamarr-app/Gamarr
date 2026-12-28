import { useSelector } from 'react-redux';
import DescriptionList from 'Components/DescriptionList/DescriptionList';
import DescriptionListItem from 'Components/DescriptionList/DescriptionListItem';
import createUISettingsSelector from 'Store/Selectors/createUISettingsSelector';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';

interface GameFileDetailsProps {
  path?: string;
  size?: number;
  dateAdded?: string;
  sceneName?: string;
  releaseGroup?: string;
}

// What a game file shows in its details, where Radarr shows media info.
function GameFileDetails({
  path,
  size,
  dateAdded,
  sceneName,
  releaseGroup,
}: GameFileDetailsProps) {
  const { shortDateFormat, timeFormat } = useSelector(
    createUISettingsSelector()
  );

  return (
    <DescriptionList>
      {path ? (
        <DescriptionListItem title={translate('Path')} data={path} />
      ) : null}

      {size ? (
        <DescriptionListItem
          title={translate('Size')}
          data={formatBytes(size)}
        />
      ) : null}

      {dateAdded ? (
        <DescriptionListItem
          title={translate('Added')}
          data={formatDateTime(dateAdded, shortDateFormat, timeFormat)}
        />
      ) : null}

      {sceneName ? (
        <DescriptionListItem title={translate('SceneName')} data={sceneName} />
      ) : null}

      {releaseGroup ? (
        <DescriptionListItem
          title={translate('ReleaseGroup')}
          data={releaseGroup}
        />
      ) : null}
    </DescriptionList>
  );
}

export default GameFileDetails;
