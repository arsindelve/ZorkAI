import React from 'react';
import Dialog from '@mui/material/Dialog';
import RecordVoiceOverIcon from '@mui/icons-material/RecordVoiceOver';
import LandscapeIcon from '@mui/icons-material/Landscape';
import SubjectIcon from '@mui/icons-material/Subject';
import AutoAwesomeIcon from '@mui/icons-material/AutoAwesome';
import {useGameContext} from '../context/GameContext';
import {Mixpanel} from '../utils/Mixpanel';
import {MEDIA_CHOICE_SETTINGS, MediaChoice, saveMediaChoice} from '../preferences/MediaChoice';

/*
 * Styled to sit beside the Preferences dialog - the same engraved dark plate and gold
 * accent - because this is, in effect, the first page of it.
 */
const COACH_STYLES = `
.coach {
    --gold: var(--pref-accent, #c49a4c);
    --gold-bright: var(--pref-accent-bright, #e3c179);
    --ink: var(--pref-text-color, #ede4d3);
    --dim: var(--pref-text-dim, #9c9384);
    --edge: var(--pref-border, rgba(196, 154, 76, 0.22));
    --raised: var(--pref-surface-raised, #221d16);
    background: var(--pref-surface, #17140f);
    color: var(--ink);
    border: 1px solid var(--edge);
    border-radius: 14px;
    overflow: hidden;
}
.coach__head {
    padding: 26px 28px 6px;
    text-align: center;
}
.coach__eyebrow {
    font-size: 0.68rem;
    letter-spacing: 0.18em;
    text-transform: uppercase;
    color: var(--gold);
    margin: 0 0 8px;
}
.coach__title {
    font-family: Platypi, Georgia, serif;
    font-size: 1.6rem;
    font-weight: 500;
    letter-spacing: 0.02em;
    margin: 0;
}
.coach__lede {
    margin: 10px auto 0;
    max-width: 34em;
    font-size: 0.9rem;
    line-height: 1.5;
    color: var(--dim);
}
/* Two by two: narration and pictures across the top, both and neither beneath. */
.coach__choices {
    display: grid;
    grid-template-columns: repeat(2, 1fr);
    gap: 14px;
    padding: 22px 28px 8px;
}
.coach__choice {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 10px;
    min-height: 170px;
    padding: 20px 18px 18px;
    font: inherit;
    color: var(--ink);
    text-align: center;
    background: var(--raised);
    border: 1px solid var(--edge);
    border-radius: 12px;
    cursor: pointer;
    transition: transform 0.15s, border-color 0.15s, background-color 0.15s;
}
.coach__choice:hover {
    transform: translateY(-2px);
    border-color: var(--gold);
    background: #2a231a;
}
.coach__choice:focus-visible {
    outline: 2px solid var(--gold-bright);
    outline-offset: 3px;
}
.coach__icon {
    display: grid;
    place-items: center;
    width: 64px;
    height: 64px;
    border-radius: 50%;
    color: var(--gold-bright);
    background: rgba(196, 154, 76, 0.12);
    border: 1px solid var(--edge);
}
.coach__icon svg {
    font-size: 34px;
}
.coach__choice-text {
    display: flex;
    flex-direction: column;
    gap: 6px;
}
.coach__choice-title {
    font-family: Platypi, Georgia, serif;
    font-size: 1.15rem;
    font-weight: 600;
    color: var(--gold-bright);
}
.coach__choice-body {
    font-size: 0.82rem;
    line-height: 1.45;
    color: var(--dim);
}
.coach__foot {
    padding: 12px 28px 22px;
    text-align: center;
    font-size: 0.74rem;
    color: var(--dim);
}

/* On a phone the tall cards don't fit one screen, and the answer that falls below
   the fold is the one nobody picks. Stack them as compact rows instead. */
@media (max-width: 640px) {
    .coach__head {
        padding: 20px 18px 2px;
    }
    .coach__title {
        font-size: 1.3rem;
    }
    .coach__choices {
        grid-template-columns: 1fr;
        gap: 10px;
        padding: 16px 16px 4px;
    }
    .coach__choice {
        flex-direction: row;
        gap: 14px;
        min-height: 0;
        padding: 14px 16px;
        text-align: left;
    }
    .coach__icon {
        flex: none;
        width: 48px;
        height: 48px;
    }
    .coach__icon svg {
        font-size: 26px;
    }
    .coach__choice-text {
        gap: 2px;
    }
    .coach__foot {
        padding: 10px 18px 18px;
    }
}
`;

const CHOICES: {choice: MediaChoice; title: string; body: string; icon: React.ReactNode}[] = [
    {
        choice: 'narration',
        title: 'Narration',
        body: 'A narrator reads every response aloud. Turn your sound on.',
        icon: <RecordVoiceOverIcon />,
    },
    {
        choice: 'images',
        title: 'Background images',
        body: 'Artwork of each room fades in behind the text the first time you arrive.',
        icon: <LandscapeIcon />,
    },
    {
        choice: 'both',
        title: 'Both',
        body: 'The narrator, and the artwork. Turn your sound on.',
        icon: <AutoAwesomeIcon />,
    },
    {
        choice: 'neither',
        title: 'Neither',
        body: 'Just the words, the way the game was played in 1980.',
        icon: <SubjectIcon />,
    },
];

export interface MediaChoiceDialogProps {
    open: boolean;
    /** Called once the player has answered or dismissed it. */
    handleClose: () => void;
    gameName: string;
}

/**
 * The first-run coach mark: one question, four big answers. Picking one writes the
 * narrator voice and artwork preferences it stands for (see MEDIA_CHOICE_SETTINGS) and
 * records the answer so the question is never asked again.
 */
export default function MediaChoiceDialog({open, handleClose, gameName}: MediaChoiceDialogProps) {
    const {setNarratorVoice, setShowLocationImages} = useGameContext();

    const choose = (choice: MediaChoice) => {
        const settings = MEDIA_CHOICE_SETTINGS[choice];
        setNarratorVoice(settings.narratorVoice);
        setShowLocationImages(settings.showLocationImages);
        saveMediaChoice(choice);
        Mixpanel.track('Choose Media', {choice});
        handleClose();
    };

    // Escape or a click outside: keep the defaults, and don't ask again.
    const dismiss = () => {
        saveMediaChoice('dismissed');
        Mixpanel.track('Dismiss Media Choice', {});
        handleClose();
    };

    return (
        <Dialog
            data-testid="media-choice-dialog"
            open={open}
            fullWidth
            maxWidth="md"
            onClose={dismiss}
            aria-labelledby="media-choice-title"
            aria-describedby="media-choice-lede"
            PaperProps={{
                sx: {
                    backgroundColor: 'transparent',
                    backgroundImage: 'none',
                    boxShadow: '0 24px 60px rgba(0, 0, 0, 0.6)',
                    borderRadius: '14px',
                    maxWidth: '640px',
                    // Narrower margins on a phone, where MUI's 32px a side is a tenth of
                    // the screen.
                    m: {xs: 2, sm: 4},
                    width: {xs: 'calc(100% - 32px)', sm: 'calc(100% - 64px)'},
                },
            }}
        >
            <style>{COACH_STYLES}</style>
            <div className="coach">
                <div className="coach__head">
                    <p className="coach__eyebrow">Before you begin</p>
                    <h2 className="coach__title" id="media-choice-title">
                        How would you like to play?
                    </h2>
                    <p className="coach__lede" id="media-choice-lede">
                        {gameName} can read the story aloud, and show you the places you visit.
                    </p>
                </div>
                <div className="coach__choices">
                    {CHOICES.map(({choice, title, body, icon}) => (
                        <button
                            key={choice}
                            type="button"
                            className="coach__choice"
                            data-testid={`media-choice-${choice}`}
                            onClick={() => choose(choice)}
                        >
                            <span className="coach__icon" aria-hidden="true">
                                {icon}
                            </span>
                            <span className="coach__choice-text">
                                <span className="coach__choice-title">{title}</span>
                                <span className="coach__choice-body">{body}</span>
                            </span>
                        </button>
                    ))}
                </div>
                <p className="coach__foot">You can change this any time in Preferences.</p>
            </div>
        </Dialog>
    );
}
