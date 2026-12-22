import InlineMarkdown from 'Components/Markdown/InlineMarkdown';
import styles from './UpdateChanges.css';

interface UpdateChangesProps {
  title: string;
  changes: string[];
}

// The backend sends one entry per change. An entry that still holds several
// lines (a pasted release body, a list from an older server) is shown as one
// list item per line instead of a single unbroken block.
function splitChanges(changes: string[]) {
  return changes
    .flatMap((change) => change.split(/\r?\n/))
    .map((line) => line.replace(/^\s*[-*+]\s+/, '').trim())
    .filter((line) => line.length > 0);
}

function UpdateChanges(props: UpdateChangesProps) {
  const { title, changes } = props;

  const uniqueChanges = [...new Set(splitChanges(changes))];

  if (uniqueChanges.length === 0) {
    return null;
  }

  return (
    <div>
      <div className={styles.title}>{title}</div>
      <ul>
        {uniqueChanges.map((change, index) => {
          const checkChange = change.replace(
            /#\d{4,5}\b/g,
            (match) =>
              `[${match}](https://github.com/gamarr-app/Gamarr/issues/${match.substring(
                1
              )})`
          );

          return (
            <li key={index}>
              <InlineMarkdown data={checkChange} />
            </li>
          );
        })}
      </ul>
    </div>
  );
}

export default UpdateChanges;
