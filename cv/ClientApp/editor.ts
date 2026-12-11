// Back-office CV editor (Views/Back/Edit.cshtml).
// Dependency-free: a contenteditable area with a formatting toolbar, a raw-HTML mode,
// and Save, talking to /Back/Get and /Back/Save.

type Mode = 'visual' | 'html';

const api = {
    // redirect: 'manual' so the PrivacyShield redirect to "/" shows up as a failure
    // instead of being followed and mistaken for success.
    async load(): Promise<string> {
        const response = await fetch('/Back/Get', { redirect: 'manual' });
        if (!response.ok) throw new Error(`Could not load the CV (${describe(response)}).`);
        return (await response.json()) as string;
    },

    async save(cv: string): Promise<void> {
        const response = await fetch('/Back/Save', {
            method: 'POST',
            redirect: 'manual',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ cv }),
        });
        if (!response.ok) throw new Error(`Could not save the CV (${describe(response)}).`);
    },
};

function describe(response: Response): string {
    return response.type === 'opaqueredirect' ? 'access denied' : `HTTP ${response.status}`;
}

class CvEditor {
    private origin = '';
    private mode: Mode = 'visual';

    constructor(
        private readonly toolbar: HTMLElement,
        private readonly visual: HTMLElement,
        private readonly source: HTMLTextAreaElement,
        private readonly saveButton: HTMLButtonElement,
        private readonly status: HTMLElement,
    ) {
        // Keep the text selection in the editing area while clicking toolbar buttons.
        toolbar.addEventListener('mousedown', e => e.preventDefault());
        toolbar.addEventListener('click', e => this.onToolbarClick(e));
        visual.addEventListener('input', () => this.refresh());
        source.addEventListener('input', () => {
            this.fitSource();
            this.refresh();
        });
        window.addEventListener('resize', () => this.fitSource());
        saveButton.addEventListener('click', () => void this.save());
    }

    /**
     * Grows the HTML source box to fit its text (the visual area, a div, grows by itself).
     * Only needed where CSS `field-sizing: content` isn't supported (see editor.css).
     */
    private fitSource(): void {
        if (this.source.hidden || CSS.supports('field-sizing', 'content')) return;

        // Shrinking to 'auto' first lets the box get smaller too; keep the page from jumping meanwhile.
        const scrollY = window.scrollY;
        this.source.style.height = 'auto';
        const borders = this.source.offsetHeight - this.source.clientHeight;
        this.source.style.height = `${this.source.scrollHeight + borders}px`;
        window.scrollTo(window.scrollX, scrollY);
    }

    async load(): Promise<void> {
        this.setStatus('Loading…');
        try {
            this.visual.innerHTML = await api.load();
            // Compare against the browser-normalised HTML, so an untouched CV isn't reported as changed.
            this.origin = this.visual.innerHTML;
            this.setStatus('');
        } catch (error) {
            this.setStatus(messageOf(error), true);
        }
        this.refresh();
    }

    private get value(): string {
        return this.mode === 'html' ? this.source.value : this.visual.innerHTML;
    }

    private refresh(): void {
        this.saveButton.hidden = this.value === this.origin;
    }

    private setStatus(text: string, isError = false): void {
        this.status.textContent = text;
        this.status.classList.toggle('is-error', isError);
    }

    private onToolbarClick(event: MouseEvent): void {
        const button = (event.target as Element).closest<HTMLButtonElement>('button[data-cmd]');
        if (!button || button.disabled) return;

        const { cmd, arg } = button.dataset;
        switch (cmd) {
            case 'html':
                this.toggleMode(button);
                break;
            case 'formatBlock':
                this.exec('formatBlock', `<${arg}>`);
                break;
            case 'insertImage':
                this.execWithUrl('insertImage', 'Image URL');
                break;
            case 'createLink':
                this.execWithUrl('createLink', 'Link URL');
                break;
            case 'clear':
                this.exec('removeFormat');
                this.exec('unlink');
                break;
            case undefined:
                break;
            default:
                this.exec(cmd);
        }
    }

    private execWithUrl(command: string, label: string): void {
        const url = prompt(label, 'https://')?.trim();
        if (url && url !== 'https://') this.exec(command, url);
    }

    private exec(command: string, value?: string): void {
        if (this.mode !== 'visual') return;
        this.visual.focus();
        // execCommand is deprecated but still supported by every browser, and it keeps the
        // browser's native undo/redo working, which a hand-rolled DOM editor would lose.
        document.execCommand(command, false, value);
        this.refresh();
    }

    private toggleMode(htmlButton: HTMLButtonElement): void {
        if (this.mode === 'visual') {
            this.source.value = this.visual.innerHTML;
            this.mode = 'html';
        } else {
            this.visual.innerHTML = this.source.value;
            this.mode = 'visual';
        }

        const isHtml = this.mode === 'html';
        this.visual.hidden = isHtml;
        this.source.hidden = !isHtml;
        this.fitSource();
        htmlButton.classList.toggle('active', isHtml);
        htmlButton.setAttribute('aria-pressed', String(isHtml));
        for (const button of this.toolbar.querySelectorAll<HTMLButtonElement>('button[data-cmd]')) {
            if (button !== htmlButton) button.disabled = isHtml;
        }
        (isHtml ? this.source : this.visual).focus();
        this.refresh();
    }

    private async save(): Promise<void> {
        const cv = this.value;
        this.saveButton.disabled = true;
        this.setStatus('Saving…');
        try {
            await api.save(cv);
            this.origin = cv;
            this.setStatus('Saved.');
        } catch (error) {
            this.setStatus(messageOf(error), true);
        } finally {
            this.saveButton.disabled = false;
            this.refresh();
        }
    }
}

function messageOf(error: unknown): string {
    return error instanceof Error ? error.message : String(error);
}

function byId<T extends HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) throw new Error(`#${id} is missing from the page.`);
    return element as T;
}

const editor = new CvEditor(
    byId('cv-toolbar'),
    byId('cv-visual'),
    byId<HTMLTextAreaElement>('cv-source'),
    byId<HTMLButtonElement>('cv-save'),
    byId('cv-status'),
);
void editor.load();
