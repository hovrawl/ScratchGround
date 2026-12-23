// The browser Designer's own dialogs, drawn as page HTML over the canvas: connecting GitHub, picking a repository,
// branch or project, and reviewing a commit. Each returns a promise that resolves to the person's answer, or to an
// empty string when they cancel. Text from GitHub is only ever set as textContent.

function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
}

// iOS zooms the page in when a field with text under 16px gets focus. The fields are 16px (app.css) so it shouldn't,
// but if the page is left zoomed when a dialog closes, snap it back: the canvas takes every touch for itself, so a
// pinch can't zoom the page out again. Capping the scale for a moment is what makes Safari let go of the zoom.
function resetZoom() {
    const viewport = window.visualViewport;
    const meta = document.querySelector('meta[name="viewport"]');
    if (!viewport || !meta || viewport.scale <= 1.01) return;
    const original = meta.content;
    meta.content = `${original}, maximum-scale=1`;
    setTimeout(() => { meta.content = original; }, 400);
}

function open(build) {
    return new Promise(resolve => {
        const dialog = element("dialog", "sg-dialog");
        const form = element("form");
        form.method = "dialog";
        dialog.append(form);
        let result = "";
        const finish = value => { result = value; dialog.close(); };
        build(form, finish);
        dialog.addEventListener("close", () => { dialog.remove(); resetZoom(); resolve(result); });
        dialog.addEventListener("cancel", () => { result = ""; });
        document.body.append(dialog);
        dialog.showModal();
    });
}

function buttons(form, finish, primaryLabel, onPrimary) {
    const row = element("div", "sg-buttons");
    const cancel = element("button", "", "Cancel");
    cancel.type = "button";
    cancel.addEventListener("click", () => finish(""));
    const primary = element("button", "sg-primary", primaryLabel);
    primary.type = "submit";
    form.addEventListener("submit", event => { event.preventDefault(); onPrimary(); });
    row.append(cancel, primary);
    form.append(row);
    return primary;
}

export function askToken(message, remember) {
    return open((form, finish) => {
        form.append(element("h2", "", "Connect GitHub"));
        form.append(element("p", "", message));
        const steps = element("ol", "sg-steps");
        for (const step of [
            "On GitHub, open Settings, Developer settings, Personal access tokens, Fine-grained tokens, and generate a new token.",
            "Under Repository access, pick the repositories you want to design.",
            "Under Repository permissions, set Contents to Read and write (Metadata stays Read-only).",
            "Copy the token and paste it here. It goes only to api.github.com."
        ]) steps.append(element("li", "", step));
        form.append(steps);
        const input = element("input");
        input.type = "password";
        input.autocomplete = "off";
        input.placeholder = "github_pat_…";
        input.required = true;
        form.append(input);
        const label = element("label", "sg-check");
        const check = element("input");
        check.type = "checkbox";
        check.checked = remember;
        label.append(check, document.createTextNode(" Remember on this device"));
        form.append(label);
        buttons(form, finish, "Connect", () => {
            if (input.value.trim()) finish(JSON.stringify({ Token: input.value.trim(), Remember: check.checked }));
        });
        setTimeout(() => input.focus(), 0);
    });
}

export function chooseItem(title, intro, itemsJson, selectedId) {
    const items = JSON.parse(itemsJson);
    return open((form, finish) => {
        form.append(element("h2", "", title));
        if (intro) form.append(element("p", "", intro));
        const filter = element("input");
        filter.type = "search";
        filter.placeholder = "Filter";
        form.append(filter);
        const list = element("div", "sg-list");
        form.append(list);
        let chosen = items.some(item => item.Id === selectedId) ? selectedId : (items[0]?.Id ?? "");
        const render = () => {
            list.replaceChildren();
            const query = filter.value.toLowerCase();
            for (const item of items) {
                if (query && !`${item.Label} ${item.Detail ?? ""}`.toLowerCase().includes(query)) continue;
                const row = element("button", item.Id === chosen ? "sg-item sg-chosen" : "sg-item");
                row.type = "button";
                row.append(element("span", "sg-label", item.Label));
                if (item.Detail) row.append(element("span", "sg-detail", item.Detail));
                row.addEventListener("click", () => { chosen = item.Id; render(); });
                row.addEventListener("dblclick", () => finish(item.Id));
                list.append(row);
            }
            if (!list.children.length) list.append(element("p", "sg-detail", "Nothing matches."));
        };
        filter.addEventListener("input", render);
        render();
        buttons(form, finish, "Open", () => { if (chosen) finish(chosen); });
        setTimeout(() => filter.focus(), 0);
    });
}

export function reviewCommit(reviewJson) {
    const review = JSON.parse(reviewJson);
    return open((form, finish) => {
        form.classList.add("sg-wide");
        form.append(element("h2", "", "Commit to GitHub"));
        form.append(element("p", "", review.Intro));
        const files = element("div", "sg-files");
        for (const file of review.Files) {
            const details = element("details");
            const summary = element("summary");
            summary.append(element("span", `sg-kind sg-${file.Kind.toLowerCase()}`, file.Kind), element("span", "", ` ${file.Path}`));
            details.append(summary);
            const diff = element("pre", "sg-diff");
            for (const line of file.Diff.split("\n")) {
                const kind = line.startsWith("+ ") ? "sg-add" : line.startsWith("- ") ? "sg-remove" : "";
                diff.append(element("span", kind, line + "\n"));
            }
            details.append(diff);
            files.append(details);
        }
        form.append(files);
        const message = element("textarea");
        message.rows = 3;
        message.placeholder = "What changed";
        message.value = review.Message;
        message.required = true;
        form.append(element("label", "sg-field", "Commit message"), message);
        const branch = element("input");
        branch.value = review.Branch;
        branch.required = true;
        branch.spellcheck = false;
        form.append(element("label", "sg-field", `Branch (${review.Branch} now; a new name makes a new branch from where you opened the project)`), branch);
        buttons(form, finish, "Commit and push", () => {
            if (message.value.trim() && branch.value.trim())
                finish(JSON.stringify({ Message: message.value.trim(), Branch: branch.value.trim() }));
        });
        setTimeout(() => message.focus(), 0);
    });
}

export function askAgent(message, address, hasSavedToken) {
    return open((form, finish) => {
        form.append(element("h2", "", "Connect to the Designer agent"));
        form.append(element("p", "", message));
        const where = element("input");
        where.value = address;
        where.required = true;
        where.spellcheck = false;
        form.append(element("label", "sg-field", "Address (ws://127.0.0.1:47120/designer on this computer, or your tunnel's wss:// address)"), where);
        const token = element("input");
        token.type = "password";
        token.autocomplete = "off";
        token.placeholder = hasSavedToken ? "Saved on this device" : "The token the agent printed";
        token.required = !hasSavedToken;
        form.append(element("label", "sg-field", "Token"), token);
        const label = element("label", "sg-check");
        const check = element("input");
        check.type = "checkbox";
        check.checked = true;
        label.append(check, document.createTextNode(" Remember on this device"));
        form.append(label);
        buttons(form, finish, "Connect", () => {
            if (where.value.trim() && (token.value.trim() || hasSavedToken))
                finish(JSON.stringify({ Address: where.value.trim(), Token: token.value.trim(), Remember: check.checked }));
        });
        setTimeout(() => (hasSavedToken ? where : token).focus(), 0);
    });
}
