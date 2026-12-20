import React, {useEffect, useRef, useState} from 'react';
import {QueryClient, QueryClientProvider} from '@tanstack/react-query';
import DialogType from '../DialogType';
import type {ISavedGame} from '../SavedGame';
import {Mixpanel} from '../utils/Mixpanel';
import {loadMediaChoice} from '../preferences/MediaChoice';
import MediaChoiceDialog from '../modal/MediaChoiceDialog';
import PreferencesModal from '../modal/PreferencesModal';
import ReleaseNotesModal from '../modal/ReleaseNotesModal';
import RestartConfirmDialog from '../modal/RestartConfirmDialog';
import RestoreModal from '../modal/RestoreModal';
import SaveModal from '../modal/SaveModal';
import VideoDialog from '../modal/VideoModal';

export interface DialogServer {
    getSavedGames: (clientId: string) => Promise<ISavedGame[]>;
}

export interface GameAppContentProps {
    server: DialogServer;
    gameName: string;
    baseFontSizePx: number;
    hasLocationImages?: boolean;
    hasNarratorVoice?: boolean;
    /**
     * Ask the "how would you like to play?" coach mark (narration, artwork, or neither)
     * when the player closes the Welcome dialog, or the intro video it leads to, and has
     * never answered it. Only for games that have both a narrator voice and artwork.
     */
    offerMediaChoice?: boolean;
    specimenCommand?: string;
    specimenRoom?: string;
    specimenBody?: string;
    clientId: string;
    dialogContext: {
        dialogToOpen: DialogType | undefined;
        setDialogToOpen: (dialog: DialogType | undefined) => void;
        setRestartGame: (restart: boolean) => void;
    };
    loadReleases: () => Promise<{date: string; name: string; notes: string}[]>;
    dialogs: {
        Restart: typeof RestartConfirmDialog;
        Restore: typeof RestoreModal;
        Save: typeof SaveModal;
        Video: typeof VideoDialog;
        ReleaseNotes: typeof ReleaseNotesModal;
        Preferences: typeof PreferencesModal;
    };
    renderGame: (latestVersion: string) => React.ReactNode;
    renderWelcome: (open: boolean, close: () => void, watchVideo: () => void) => React.ReactNode;
}

export default function GameAppContent({
    server,
    gameName,
    baseFontSizePx,
    hasLocationImages,
    hasNarratorVoice,
    offerMediaChoice = false,
    specimenCommand,
    specimenRoom,
    specimenBody,
    clientId,
    dialogContext,
    loadReleases,
    dialogs,
    renderGame,
    renderWelcome,
}: GameAppContentProps) {
    const {
        Restart: RestartDialog,
        Restore: RestoreDialog,
        Save: SaveDialog,
        Video: VideoModal,
        ReleaseNotes: ReleaseNotesDialog,
        Preferences: PreferencesDialog,
    } = dialogs;
    const [queryClient] = useState(() => new QueryClient());
    const [savedGames, setSavedGames] = useState<ISavedGame[]>([]);
    const [openDialog, setOpenDialog] = useState<DialogType | undefined>();
    const [releases, setReleases] = useState<{date: string; name: string; notes: string}[]>([]);
    const [latestVersion, setLatestVersion] = useState('');
    const {dialogToOpen, setDialogToOpen, setRestartGame} = dialogContext;
    // True from the moment the Welcome dialog opens until the player leaves it - directly,
    // or by way of the intro video it offers. The video can also be opened from the menu,
    // and closing it then must not raise the coach mark.
    const inWelcomeFlow = useRef(false);

    useEffect(() => {
        loadReleases()
            .then((data) => {
                setReleases(data);
                setLatestVersion(data[0]?.name ?? '');
            })
            .catch((error) => console.error('Error fetching releases:', error));
    }, [loadReleases]);

    useEffect(() => {
        if (!dialogToOpen) return;
        const open = async () => {
            if (dialogToOpen === DialogType.Save || dialogToOpen === DialogType.Restore) {
                setSavedGames(await server.getSavedGames(clientId));
            }
            if (dialogToOpen === DialogType.Video) Mixpanel.track('Open Video Dialog', {});
            if (dialogToOpen === DialogType.Welcome) {
                Mixpanel.track('Open Welcome Dialog', {});
                inWelcomeFlow.current = true;
            }
            if (dialogToOpen === DialogType.ReleaseNotes)
                Mixpanel.track('Open Release Notes Dialog', {});
            if (dialogToOpen === DialogType.Preferences)
                Mixpanel.track('Open Preferences Dialog', {});
            setOpenDialog(dialogToOpen);
            setDialogToOpen(undefined);
        };
        open().catch((error) => console.error('Error handling dialog:', error));
    }, [clientId, dialogToOpen, server, setDialogToOpen]);

    const close = () => setOpenDialog(undefined);
    const closeTracked = (name: string) => {
        close();
        Mixpanel.track(name, {});
    };

    // Leaving the Welcome dialog (or its video) is the end of the first-run introduction:
    // the moment to ask, once, how the player wants the game dressed.
    const closeWelcomeFlow = (name: string) => {
        closeTracked(name);
        const wasWelcome = inWelcomeFlow.current;
        inWelcomeFlow.current = false;
        if (wasWelcome && offerMediaChoice && loadMediaChoice() === undefined) {
            setOpenDialog(DialogType.MediaChoice);
            Mixpanel.track('Open Media Choice Dialog', {});
        }
    };

    return (
        <QueryClientProvider client={queryClient}>
            {renderGame(latestVersion)}
            <RestartDialog
                open={openDialog === DialogType.Restart}
                setOpen={(open) => !open && close()}
                onConfirm={() => setRestartGame(true)}
            />
            <RestoreDialog
                games={savedGames}
                open={openDialog === DialogType.Restore}
                setOpen={(open) => !open && close()}
            />
            <SaveDialog
                games={savedGames}
                open={openDialog === DialogType.Save}
                setOpen={(open) => !open && close()}
            />
            <VideoModal
                open={openDialog === DialogType.Video}
                handleClose={() => closeWelcomeFlow('Close Video Dialog')}
            />
            <ReleaseNotesDialog
                open={openDialog === DialogType.ReleaseNotes}
                releases={releases}
                gameName={gameName}
                handleClose={() => closeTracked('Close Release Notes Dialog')}
            />
            <PreferencesDialog
                open={openDialog === DialogType.Preferences}
                baseFontSizePx={baseFontSizePx}
                hasLocationImages={hasLocationImages}
                hasNarratorVoice={hasNarratorVoice}
                specimenCommand={specimenCommand}
                specimenRoom={specimenRoom}
                specimenBody={specimenBody}
                handleClose={() => closeTracked('Close Preferences Dialog')}
            />
            {renderWelcome(
                openDialog === DialogType.Welcome,
                () => closeWelcomeFlow('Close Welcome Dialog'),
                () => setOpenDialog(DialogType.Video),
            )}
            {offerMediaChoice && (
                <MediaChoiceDialog
                    open={openDialog === DialogType.MediaChoice}
                    gameName={gameName}
                    handleClose={close}
                />
            )}
        </QueryClientProvider>
    );
}
