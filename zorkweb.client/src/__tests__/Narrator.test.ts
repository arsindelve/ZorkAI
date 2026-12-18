import {
    Narrator,
    narrationText,
    NarratorAudio,
    openingDescription,
    withoutRoomName,
} from '@zork-ai/shared-types';

const okReply = (audio = 'AAAA', contentType = 'audio/mpeg') =>
    ({ok: true, status: 200, json: async () => ({audio, contentType})}) as unknown as Response;

const fakeAudio = () => {
    const audio: NarratorAudio & {play: jest.Mock; pause: jest.Mock} = {
        play: jest.fn().mockResolvedValue(undefined),
        pause: jest.fn(),
    };
    return audio;
};

describe('narrationText', () => {
    test('strips markup and decodes entities', () => {
        expect(
            narrationText(
                '<span class="room-header">West of House</span>You are&nbsp;here.<br />A &amp; B',
            ),
        ).toBe('West of House You are here. A & B');
    });

    test('collapses the engine padding', () => {
        expect(narrationText('  Taken.\n\n   ')).toBe('Taken.');
    });

    test('is empty for nothing', () => {
        expect(narrationText(undefined)).toBe('');
    });
});

describe('withoutRoomName', () => {
    test('drops the room-name line so the voice starts with the description', () => {
        expect(
            withoutRoomName(
                'North of House\r\nYou are facing the north side.\r\n',
                'North of House',
            ),
        ).toBe('You are facing the north side.\r\n');
    });

    test('matches the room name regardless of capitalisation', () => {
        expect(
            withoutRoomName('West of House\nYou are standing in a field.', 'West Of House'),
        ).toBe('You are standing in a field.');
    });

    test('leaves a response without a room line alone', () => {
        expect(withoutRoomName('Taken.', 'West Of House')).toBe('Taken.');
    });

    test('does not cut the room name out of the middle of a sentence', () => {
        const text = 'You can see the Kitchen from here.';
        expect(withoutRoomName(text, 'Kitchen')).toBe(text);
    });

    test('treats regex characters in the name literally', () => {
        expect(withoutRoomName('Hall (North)\nA lamp is here.', 'Hall (North)')).toBe(
            'A lamp is here.',
        );
    });

    test('changes nothing when there is no room name', () => {
        expect(withoutRoomName('Taken.', undefined)).toBe('Taken.');
    });
});

describe('openingDescription', () => {
    const newGame = [
        '',
        'ZORK AI One: The Great Underground Empire Re-Imagined',
        'ZORK is a registered trademark of Infocom, Inc.',
        'Revision 76 / Serial number 840509',
        '',
        'West of House',
        'You are standing in an open field west of a white house, with a boarded front door.',
        'There is a small mailbox here.',
        '',
    ].join('\r\n');

    test('a new game starts at the room description, skipping the banner and room name', () => {
        expect(openingDescription(newGame, 'West Of House')).toBe(
            'You are standing in an open field west of a white house, with a boarded front door.\n' +
                'There is a small mailbox here.',
        );
    });

    test('a returning player hears only the room they are in, not the old transcript', () => {
        const history = [
            '> go west',
            'West of House',
            'You are standing in an open field.',
            '',
            '> go north',
            'North of House',
            'You are facing the north side of a white house.',
            '',
            '> inventory',
            'You are empty-handed.',
        ].join('\n');

        expect(openingDescription(history, 'North of House')).toBe(
            'You are facing the north side of a white house.',
        );
    });

    test('Planetfall opens with its prologue, then the first room, without the title block', () => {
        const planetfall = [
            'Infocom interactive fiction - a science fiction story',
            'PLANETFALL is a registered trademark of Infocom, Inc.',
            '',
            'Another routine day of drudgery aboard the Stellar Patrol Ship Feinstein.',
            '',
            'Deck Nine',
            'This is a featureless corridor.',
        ].join('\n');

        expect(openingDescription(planetfall, 'Deck Nine')).toBe(
            'Another routine day of drudgery aboard the Stellar Patrol Ship Feinstein.\n\n' +
                'This is a featureless corridor.',
        );
    });

    test('a returning player with no transcript hears the fresh look, without the room name', () => {
        expect(
            openingDescription(
                'West of House\nYou are standing in an open field.',
                'West Of House',
            ),
        ).toBe('You are standing in an open field.');
    });

    test('says nothing when there is nothing past the title block', () => {
        expect(openingDescription('Welcome back.', 'Kitchen')).toBe('');
        expect(openingDescription('> look\nIt is dark.', 'Kitchen')).toBe('');
    });
});

describe('Narrator', () => {
    test('posts the text to the narrate endpoint and plays the reply', async () => {
        const fetchMock = jest.fn().mockResolvedValue(okReply('QUJD'));
        const audio = fakeAudio();
        const createAudio = jest.fn().mockReturnValue(audio);
        const narrator = new Narrator('https://api/ZorkOne', {fetch: fetchMock, createAudio});

        await narrator.speak('You are in a maze.');

        expect(fetchMock).toHaveBeenCalledWith(
            'https://api/ZorkOne/narrate',
            expect.objectContaining({
                method: 'POST',
                body: JSON.stringify({text: 'You are in a maze.'}),
            }),
        );
        expect(createAudio).toHaveBeenCalledWith('data:audio/mpeg;base64,QUJD');
        expect(audio.play).toHaveBeenCalled();
    });

    test('says nothing, and asks nothing, for an empty response', async () => {
        const fetchMock = jest.fn();
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await narrator.speak('   ');

        expect(fetchMock).not.toHaveBeenCalled();
    });

    test('stays silent when narration is unavailable (204)', async () => {
        const fetchMock = jest.fn().mockResolvedValue({ok: true, status: 204} as Response);
        const createAudio = jest.fn();
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio});

        await narrator.speak('Taken.');

        expect(createAudio).not.toHaveBeenCalled();
    });

    test('swallows failures so the game is never disturbed', async () => {
        const fetchMock = jest.fn().mockRejectedValue(new Error('offline'));
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await expect(narrator.speak('Taken.')).resolves.toBeUndefined();
    });

    test('a newer response cuts off the line in progress', async () => {
        const first = fakeAudio();
        const second = fakeAudio();
        const createAudio = jest.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
        const narrator = new Narrator('https://api', {
            fetch: jest.fn().mockResolvedValue(okReply()),
            createAudio,
        });

        await narrator.speak('First.');
        await narrator.speak('Second.');

        expect(first.pause).toHaveBeenCalled();
        expect(second.play).toHaveBeenCalled();
    });

    test('drops a reply that arrives after it was superseded', async () => {
        let resolveSlow: (r: Response) => void = () => {};
        const slow = new Promise<Response>((resolve) => (resolveSlow = resolve));
        const fetchMock = jest
            .fn()
            .mockReturnValueOnce(slow)
            .mockResolvedValueOnce(okReply('TkVX'));
        const createAudio = jest.fn().mockImplementation(() => fakeAudio());
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio});

        const firstSpeech = narrator.speak('Old.');
        await narrator.speak('New.');
        resolveSlow(okReply('T0xE'));
        await firstSpeech;

        expect(createAudio).toHaveBeenCalledTimes(1);
        expect(createAudio).toHaveBeenCalledWith('data:audio/mpeg;base64,TkVX');
    });

    test('stop() silences the current line and drops a pending one', async () => {
        let resolveSlow: (r: Response) => void = () => {};
        const slow = new Promise<Response>((resolve) => (resolveSlow = resolve));
        const createAudio = jest.fn();
        const narrator = new Narrator('https://api', {
            fetch: jest.fn().mockReturnValue(slow),
            createAudio,
        });

        const speech = narrator.speak('Hello.');
        narrator.stop();
        resolveSlow(okReply());
        await speech;

        expect(createAudio).not.toHaveBeenCalled();
    });
});
