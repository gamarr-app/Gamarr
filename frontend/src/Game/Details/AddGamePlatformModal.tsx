import { useCallback, useEffect } from 'react';
import { useDispatch } from 'react-redux';
import AddNewGameModal from 'AddGame/AddNewGame/AddNewGameModal';
import Game from 'Game/Game';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { clearAddGame } from 'Store/Actions/addGameActions';
import { fetchRootFolders } from 'Store/Actions/rootFolderActions';

interface GameFolder {
  folder: string;
}

interface AddGamePlatformModalProps {
  isOpen: boolean;
  game: Game;
  onModalClose: () => void;
}

// Adds a separate library entry, with its own quality profile and root folder,
// for a platform of a title that is already in the library.
function AddGamePlatformModal({
  isOpen,
  game,
  onModalClose,
}: AddGamePlatformModalProps) {
  const dispatch = useDispatch();

  const { data } = useApiQuery<GameFolder>({
    path: `/game/${game.id}/folder`,
    queryOptions: { enabled: isOpen },
  });

  useEffect(() => {
    if (isOpen) {
      dispatch(fetchRootFolders());
    }
  }, [isOpen, dispatch]);

  const handleModalClose = useCallback(() => {
    dispatch(clearAddGame());
    onModalClose();
  }, [dispatch, onModalClose]);

  return (
    <AddNewGameModal
      isOpen={isOpen}
      igdbId={game.igdbId}
      steamAppId={game.steamAppId}
      rawgId={game.rawgId}
      title={game.title}
      year={game.year}
      overview={game.overview}
      folder={data?.folder ?? ''}
      images={game.images}
      platforms={game.platforms}
      onModalClose={handleModalClose}
    />
  );
}

export default AddGamePlatformModal;
