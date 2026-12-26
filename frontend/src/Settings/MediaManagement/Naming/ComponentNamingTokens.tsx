import FieldSet from 'Components/FieldSet';
import InlineMarkdown from 'Components/Markdown/InlineMarkdown';
import { sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { FormatComponent } from './ComponentFormatFields';
import NamingOption from './NamingOption';
import TokenCase from './TokenCase';
import TokenSeparator from './TokenSeparator';
import styles from './NamingModal.css';

const updateFileNameTokens = [
  {
    token: '{Game Title} - {Update Version}',
    example: 'The Game - Title - v1.5',
  },
  {
    token: 'Updates/{Game Title} - {[Update Version]}{[Quality Full]}',
    example: 'Updates/The Game - Title - [v1.5]',
  },
];

const dlcFileNameTokens = [
  { token: '{DLC Title}', example: 'The Game - The Expansion' },
  {
    token: 'DLC/{Game Title} - {DLC Title}',
    example: 'DLC/The Game - Title - The Expansion',
  },
];

const updateTokens = [{ token: '{Update Version}', example: 'v1.5' }];

const dlcTokens = [
  { token: '{DLC Title}', example: 'The Game: The Expansion' },
  { token: '{DLC CleanTitle}', example: 'The Game The Expansion' },
  { token: '{DLC Title:30}', example: 'The Game: The Expansio...' },
];

interface ComponentNamingTokensProps {
  component: FormatComponent;
  tokenSeparator: TokenSeparator;
  tokenCase: TokenCase;
  onPress: (option: { isFullFilename: boolean; tokenValue: string }) => void;
}

// The tokens for update and DLC file names, which only games have.
function ComponentNamingTokens({
  component,
  tokenSeparator,
  tokenCase,
  onPress,
}: ComponentNamingTokensProps) {
  return (
    <>
      <FieldSet legend={translate('FileNames')}>
        <div className={styles.groups}>
          {(component === 'update'
            ? updateFileNameTokens
            : dlcFileNameTokens
          ).map(({ token, example }) => (
            <NamingOption
              key={token}
              token={token}
              example={example}
              isFullFilename={true}
              tokenSeparator={tokenSeparator}
              tokenCase={tokenCase}
              size={sizes.LARGE}
              onPress={onPress}
            />
          ))}
        </div>

        <div className={styles.footNote}>
          <InlineMarkdown
            data={translate(
              component === 'update'
                ? 'UpdateFileFormatFootNote'
                : 'DlcFileFormatFootNote'
            )}
          />
        </div>
      </FieldSet>

      <FieldSet
        legend={translate(
          component === 'update' ? 'UpdateTokens' : 'DlcTokens'
        )}
      >
        <div className={styles.groups}>
          {(component === 'update' ? updateTokens : dlcTokens).map(
            ({ token, example }) => (
              <NamingOption
                key={token}
                token={token}
                example={example}
                tokenSeparator={tokenSeparator}
                tokenCase={tokenCase}
                onPress={onPress}
              />
            )
          )}
        </div>
      </FieldSet>
    </>
  );
}

export default ComponentNamingTokens;
