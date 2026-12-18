import {Narrator, NarratorAudio, SILENCE} from '@zork-ai/shared-types';

const okReply = (audio = 'AAAA', contentType = 'audio/mpeg') =>
    ({ok: true, status: 200, json: async () => ({audio, contentType})}) as unknown as Response;

const fakeAudio = () => {
    const audio: NarratorAudio & {play: jest.Mock; pause: jest.Mock; sources: string[]} = {
        sources: [],
        get src() {
            return this.sources.at(-1) ?? '';
        },
        set src(value: string) {
            this.sources.push(value);
        },
        play: jest.fn().mockResolvedValue(undefined),
        pause: jest.fn(),
    };
    return audio;
};

const line = (response: string, token: string | null = 'tok') => ({
    response,
    locationName: 'Maze',
    token,
});

describe('Narrator', () => {
    test('posts the raw response, its room and its token to the narrate endpoint, and plays the reply', async () => {
        const fetchMock = jest.fn().mockResolvedValue(okReply('QUJD'));
        const audio = fakeAudio();
        const narrator = new Narrator('https://api/ZorkOne', {
            fetch: fetchMock,
            createAudio: () => audio,
        });

        await narrator.speak({...line('Maze\nYou are in a maze.'), opening: true});

        expect(fetchMock).toHaveBeenCalledWith(
            'https://api/ZorkOne/narrate',
            expect.objectContaining({
                method: 'POST',
                body: JSON.stringify({
                    response: 'Maze\nYou are in a maze.',
                    locationName: 'Maze',
                    token: 'tok',
                    opening: true,
                }),
            }),
        );
        expect(audio.src).toBe('data:audio/mpeg;base64,QUJD');
        expect(audio.play).toHaveBeenCalled();
    });

    test('sends angle-bracketed game text untouched (it is prose, not markup)', async () => {
        const fetchMock = jest.fn().mockResolvedValue(okReply());
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await narrator.speak(line('Tiim iz kritikul. <reepeet\nmesij>'));

        expect(JSON.parse(fetchMock.mock.calls[0][1].body).response).toBe(
            'Tiim iz kritikul. <reepeet\nmesij>',
        );
    });

    test('says nothing, and asks nothing, for an empty response', async () => {
        const fetchMock = jest.fn();
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await narrator.speak(line('   '));

        expect(fetchMock).not.toHaveBeenCalled();
    });

    test('asks nothing for a response the server did not sign', async () => {
        const fetchMock = jest.fn();
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await narrator.speak(line('Taken.', null));

        expect(fetchMock).not.toHaveBeenCalled();
    });

    test('stays silent when narration is unavailable (204)', async () => {
        const fetchMock = jest.fn().mockResolvedValue({ok: true, status: 204} as Response);
        const createAudio = jest.fn(fakeAudio);
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio});

        await narrator.speak(line('Taken.'));

        expect(createAudio).not.toHaveBeenCalled();
    });

    test('swallows failures so the game is never disturbed', async () => {
        const fetchMock = jest.fn().mockRejectedValue(new Error('offline'));
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        await expect(narrator.speak(line('Taken.'))).resolves.toBeUndefined();
    });

    test('plays every line through one audio element, so a Safari unlock lasts', async () => {
        const audio = fakeAudio();
        const createAudio = jest.fn(() => audio);
        const narrator = new Narrator('https://api', {
            fetch: jest.fn().mockResolvedValue(okReply()),
            createAudio,
        });

        await narrator.speak(line('First.'));
        await narrator.speak(line('Second.'));

        expect(createAudio).toHaveBeenCalledTimes(1);
        expect(audio.pause).toHaveBeenCalled();
        expect(audio.play).toHaveBeenCalledTimes(2);
    });

    test('unlock() plays silence on the same element, once', async () => {
        const audio = fakeAudio();
        const narrator = new Narrator('https://api', {fetch: jest.fn(), createAudio: () => audio});

        narrator.unlock();
        await Promise.resolve();
        narrator.unlock();

        expect(audio.sources).toEqual([SILENCE]);
        expect(audio.play).toHaveBeenCalledTimes(1);
    });

    test('unlock() tries again after the browser refused', async () => {
        const audio = fakeAudio();
        audio.play.mockRejectedValueOnce(new Error('NotAllowedError'));
        const narrator = new Narrator('https://api', {fetch: jest.fn(), createAudio: () => audio});

        narrator.unlock();
        await Promise.resolve();
        await Promise.resolve();
        narrator.unlock();

        expect(audio.play).toHaveBeenCalledTimes(2);
    });

    test('a newer response abandons the request still in flight', async () => {
        const signals: AbortSignal[] = [];
        const fetchMock = jest.fn((_url: string, init: RequestInit) => {
            signals.push(init.signal!);
            return new Promise<Response>(() => {});
        });
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: fakeAudio});

        void narrator.speak(line('Old.'));
        void narrator.speak(line('New.'));

        expect(signals[0].aborted).toBe(true);
        expect(signals[1].aborted).toBe(false);
    });

    test('drops a reply that arrives after it was superseded', async () => {
        let resolveSlow: (r: Response) => void = () => {};
        const slow = new Promise<Response>((resolve) => (resolveSlow = resolve));
        const fetchMock = jest
            .fn()
            .mockReturnValueOnce(slow)
            .mockResolvedValueOnce(okReply('TkVX'));
        const audio = fakeAudio();
        const narrator = new Narrator('https://api', {fetch: fetchMock, createAudio: () => audio});

        const firstSpeech = narrator.speak(line('Old.'));
        await narrator.speak(line('New.'));
        resolveSlow(okReply('T0xE'));
        await firstSpeech;

        expect(audio.sources).toEqual(['data:audio/mpeg;base64,TkVX']);
    });

    test('stop() aborts a pending line and plays nothing', async () => {
        let signal: AbortSignal | undefined;
        let resolveSlow: (r: Response) => void = () => {};
        const createAudio = jest.fn(fakeAudio);
        const narrator = new Narrator('https://api', {
            fetch: jest.fn((_url: string, init: RequestInit) => {
                signal = init.signal!;
                return new Promise<Response>((resolve) => (resolveSlow = resolve));
            }),
            createAudio,
        });

        const speech = narrator.speak(line('Hello.'));
        narrator.stop();
        resolveSlow(okReply());
        await speech;

        expect(signal!.aborted).toBe(true);
        expect(createAudio).not.toHaveBeenCalled();
    });
});
