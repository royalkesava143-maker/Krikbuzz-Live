"use strict";

const MATCH_ID = "demo";
const BASE = `/api/matches/${MATCH_ID}`;
const MAX_BALLS = 100;
const $ = id => document.getElementById(id);

const state = {
    token: "",
    user: null,
    balls: new Map(),
    chats: new Map(),
    summaries: new Map(),
    lastSeq: 0,
    scoreSeq: 0,
    innings: 0,
    target: null,
    predictions: [],
    socket: null,
    connected: false,
    reconnectTimer: null,
    retryDelay: 1000,
    predictionRefresh: 0,
    predictionRequest: 0,
    predictionBusy: false,
    started: false
};

async function api(path, options = {}) {
    const headers = { Accept: "application/json" };

    if (options.body !== undefined) {
        headers["Content-Type"] = "application/json";
    }

    if (options.auth && state.token) {
        headers.Authorization = `Bearer ${state.token}`;
    }

    const response = await fetch(path, {
        method: options.method || "GET",
        headers,
        body: options.body === undefined
            ? undefined
            : JSON.stringify(options.body),
        cache: "no-store",
        signal: AbortSignal.timeout(35000)
    });

    const data = await response.json().catch(() => ({}));

    if (!response.ok) {
        if (response.status === 401 && options.auth) {
            clearSession();
        }

        const error = new Error(
            data.error || data.message || data.title ||
            `Request failed (${response.status})`
        );

        error.status = response.status;
        throw error;
    }

    return data;
}

function element(tag, text, className) {
    const node = document.createElement(tag);

    if (text !== undefined && text !== null) {
        node.textContent = String(text);
    }

    if (className) {
        node.className = className;
    }

    return node;
}

function message(id, text, error = false) {
    const node = $(id);
    node.textContent = text;
    node.classList.toggle("error", error);
}

function notice(text) {
    $("notice").textContent = text;
    $("notice").hidden = !text;
}

function timeLabel(value) {
    const date = new Date(value);

    return Number.isNaN(date.getTime())
        ? ""
        : date.toLocaleTimeString([], {
            hour: "2-digit",
            minute: "2-digit"
        });
}

function setConnection(online, label) {
    state.connected = online;
    const node = $("connection");
    node.textContent = label;
    node.classList.toggle("online", online);
    node.classList.toggle("offline", !online);
    updateControls();
}

function updateControls() {
    const fan = state.user?.role === "fan";

    const alreadyPredicted = state.target &&
        state.predictions.some(p =>
            p.innings === state.target.innings &&
            p.over === state.target.over
        );

    $("predictionButton").disabled =
        !fan || !state.connected || !state.target ||
        alreadyPredicted || state.predictionBusy;

    $("chatButton").disabled = !fan || !state.connected;
    $("askButton").disabled = !state.user || !state.connected;
}

function saveSession(data) {
    state.token = data.token;
    state.user = data.user;

    sessionStorage.setItem(
        "krikbuzz.session",
        JSON.stringify(data)
    );

    renderAccount();
}

function restoreSession() {
    try {
        const data = JSON.parse(
            sessionStorage.getItem("krikbuzz.session") || "null"
        );

        if (data?.token && data?.user) {
            state.token = data.token;
            state.user = data.user;
        }
    } catch {
        sessionStorage.removeItem("krikbuzz.session");
    }

    renderAccount();
}

function clearSession() {
    state.token = "";
    state.user = null;
    state.predictions = [];
    sessionStorage.removeItem("krikbuzz.session");

    renderAccount();
    renderPredictions();
}

function renderAccount() {
    $("authForm").hidden = Boolean(state.user);
    $("logout").hidden = !state.user;

    $("accountStatus").textContent = state.user
        ? `Signed in as ${state.user.name} (${state.user.role})`
        : "Sign in to predict, chat and ask AI.";

    updateControls();
}

$("authMode").addEventListener("change", () => {
    const signup = $("authMode").value === "signup";

    $("nameGroup").hidden = !signup;
    $("name").required = signup;
    $("authButton").textContent =
        signup ? "Create account" : "Login";

    $("password").autocomplete =
        signup ? "new-password" : "current-password";
});

$("authForm").addEventListener("submit", async event => {
    event.preventDefault();

    if (!$("adult").checked) {
        message("authStatus", "Age confirmation is required.", true);
        return;
    }

    const mode = $("authMode").value;

    const body = {
        email: $("email").value.trim(),
        password: $("password").value
    };

    if (mode === "signup") {
        body.name = $("name").value.trim();
    }

    $("authButton").disabled = true;
    message("authStatus", "Please wait...");

    try {
        const data = await api(`/api/auth/${mode}`, {
            method: "POST",
            body
        });

        saveSession(data);
        $("password").value = "";
        message("authStatus", "Authentication successful.");
        await refreshMyPredictions();
    } catch (error) {
        message("authStatus", error.message, true);
    } finally {
        $("authButton").disabled = false;
    }
});

$("logout").addEventListener("click", () => {
    clearSession();
    message("authStatus", "You have been logged out.");
});

function renderScore(score) {
    const seq = Number(score.lastSeq ?? score.seq ?? 0);

    if (seq < state.scoreSeq) {
        return;
    }

    state.scoreSeq = seq;
    state.innings = score.innings;

    $("score").textContent =
        `${score.totalRuns ?? score.runs}/${score.totalWickets ?? score.wickets}`;

    $("innings").textContent = `Innings ${score.innings}`;
    $("overs").textContent = score.overs;
    $("runRate").textContent = Number(score.runRate || 0).toFixed(2);
    $("sequence").textContent = seq;

    if (score.teamA && score.teamB) {
        $("matchTitle").textContent =
            `${score.teamA} vs ${score.teamB}`;
    }

    if (score.battingTeam) {
        $("battingTeam").textContent =
            `${score.battingTeam} batting`;
    } else if (score.batter) {
        $("battingTeam").textContent =
            `${score.batter} batting`;
    }
    document.querySelector(".live-label").textContent = "● LIVE SIMULATION";
}

function saveOfflineScore() {
    try {
        const ids = ["matchTitle", "battingTeam", "score", "innings", "overs", "runRate", "sequence"];
        const latest = [...state.balls.values()]
            .filter(b => b.innings === state.innings && b.seq <= state.scoreSeq)
            .sort((a, b) => b.seq - a.seq).slice(0, 12).reverse();
        if (!latest.length || latest[latest.length - 1].seq !== state.scoreSeq) return;
        localStorage.setItem("krikbuzz.score.v1", JSON.stringify({
            savedAt: new Date().toISOString(),
            values: Object.fromEntries(ids.map(id => [id, $(id).textContent])),
            recent: latest.map(b => ({ label: ballLabel(b), wicket: b.isWicket, boundary: b.runs === 4 || b.runs === 6, seq: b.seq }))
        }));
        $("savedScoreStatus").textContent = "Last updated: " + new Date().toLocaleTimeString();
    } catch { /* Storage may be unavailable. */ }
}
function showOfflineScore() {
    try {
        const saved = JSON.parse(localStorage.getItem("krikbuzz.score.v1") || "null");
        if (!saved?.values) return;
        const chips = document.createDocumentFragment();
        for (const b of (Array.isArray(saved.recent) ? saved.recent.slice(-12) : [])) {
            const chip = element("span", b.label, "ball-chip");
            if (b.wicket) chip.classList.add("wicket");
            else if (b.boundary) chip.classList.add("boundary");
            chip.title = `Saved delivery ${b.seq}: ${b.label}`;
            chip.setAttribute("aria-label", chip.title);
            chips.append(chip);
        }
        $("recentBalls").replaceChildren(chips);
        for (const id of ["matchTitle", "battingTeam", "score", "innings", "overs", "runRate", "sequence"]) {
            if (typeof saved.values[id] === "string") $(id).textContent = saved.values[id];
        }
        $("savedScoreStatus").textContent = "Offline saved score · " + new Date(saved.savedAt).toLocaleString();
        document.querySelector(".live-label").textContent = "SAVED SCORE — NOT LIVE";
    } catch { /* No usable snapshot. */ }
}

function ballLabel(ball) {
    if (ball.isWicket) return "W";
    if (!ball.isLegal && ball.extraType === "wide") return "Wd";
    if (!ball.isLegal) return "Nb";

    return String(ball.runs + ball.extras);
}

function mergeBall(ball) {
    const seq = Number(ball.seq);

    if (!Number.isSafeInteger(seq)) return;

    const existing = state.balls.get(seq);

    if (existing?.isAiCommentary && !ball.isAiCommentary) {
        ball.commentary = existing.commentary;
        ball.isAiCommentary = true;
    }

    state.balls.set(seq, ball);

    const keys = [...state.balls.keys()].sort((a, b) => a - b);

    while (keys.length > MAX_BALLS) {
        state.balls.delete(keys.shift());
    }
}

function renderBalls() {
    const balls = [...state.balls.values()]
        .sort((a, b) => b.seq - a.seq);

    const feed = $("ballFeed");
    const fragment = document.createDocumentFragment();

    if (!balls.length) {
        fragment.append(element("p", "Waiting for the first delivery."));
    }

    for (const ball of balls) {
        const item = element("article", null, "feed-item");
        const top = element("div", null, "feed-top");

        const heading = element(
            "strong",
            `Innings ${ball.innings} · ${ball.over}.${ball.ballNumber}`
        );

        const badge = element(
            "span",
            ball.isAiCommentary ? "AI" : "Live",
            "tag"
        );

        top.append(heading, badge);

        const commentary = element(
            "p",
            ball.commentary || "Commentary pending.",
            ball.isWicket ? "wicket-text" : ""
        );

        const meta = element(
            "div",
            `${ball.bowler} to ${ball.batter} · #${ball.seq}`,
            "feed-meta"
        );

        item.append(top, commentary, meta);
        fragment.append(item);
    }

    feed.replaceChildren(fragment);

    const recent = $("recentBalls");
    const chips = document.createDocumentFragment();

    const latest = balls
        .filter(b => b.innings === state.innings)
        .slice(0, 12)
        .reverse();

    for (const ball of latest) {
        const chip = element("span", ballLabel(ball), "ball-chip");

        if (ball.isWicket) {
            chip.classList.add("wicket");
        } else if (ball.runs === 4 || ball.runs === 6) {
            chip.classList.add("boundary");
        }

        chip.title = `Delivery ${ball.seq}: ${ball.commentary}`;
        chip.setAttribute("aria-label", chip.title);
        chips.append(chip);
    }

    recent.replaceChildren(chips);
    if (state.connected || !state.started) saveOfflineScore();
}

async function refreshRecentBalls() {
    const since = Math.max(0, state.lastSeq - MAX_BALLS);
    const data = await api(`${BASE}/balls?since=${since}`);

    for (const ball of data.balls || []) {
        mergeBall(ball);
    }

    renderBalls();
}

function renderLeaderboard(rows) {
    const body = $("leaderboardBody");
    const fragment = document.createDocumentFragment();

    if (!rows?.length) {
        const tr = element("tr");
        const td = element("td", "No predictions yet.");
        td.colSpan = 4;
        tr.append(td);
        fragment.append(tr);
    }

    for (const row of rows || []) {
        const tr = element("tr");

        for (const value of [
            row.rank,
            row.name,
            row.points,
            row.correct
        ]) {
            tr.append(element("td", value));
        }

        fragment.append(tr);
    }

    body.replaceChildren(fragment);
}

async function refreshLeaderboard() {
    const data = await api(`${BASE}/leaderboard`);
    renderLeaderboard(data.leaderboard || []);
}

function mergeChat(chat) {
    if (!chat.id) return;

    state.chats.set(chat.id, chat);

    const ordered = [...state.chats.values()]
        .sort((a, b) => new Date(a.createdAt) - new Date(b.createdAt));

    while (ordered.length > 100) {
        state.chats.delete(ordered.shift().id);
    }
}

function renderChat() {
    const feed = $("chatFeed");
    const fragment = document.createDocumentFragment();

    const messages = [...state.chats.values()]
        .sort((a, b) => new Date(a.createdAt) - new Date(b.createdAt));

    if (!messages.length) {
        fragment.append(element("p", "No messages yet."));
    }

    for (const chat of messages) {
        const item = element("article", null, "chat-item");

        item.append(
            element("div", chat.userName || "Fan", "chat-name"),
            element("p", chat.text),
            element("small", timeLabel(chat.createdAt), "feed-meta")
        );

        fragment.append(item);
    }

    const nearBottom =
        feed.scrollHeight - feed.scrollTop - feed.clientHeight < 80;

    feed.replaceChildren(fragment);

    if (nearBottom) {
        feed.scrollTop = feed.scrollHeight;
    }
}

async function refreshChat() {
    const data = await api(`${BASE}/chat`);

    for (const chat of data.messages || []) {
        mergeChat(chat);
    }

    renderChat();
}

$("chatForm").addEventListener("submit", async event => {
    event.preventDefault();

    const text = $("chatText").value.trim();

    if (!text || state.user?.role !== "fan") return;

    $("chatButton").disabled = true;
    message("chatStatus", "Checking message...");

    try {
        const chat = await api(`${BASE}/chat`, {
            method: "POST",
            auth: true,
            body: { text }
        });

        mergeChat(chat);
        renderChat();

        $("chatText").value = "";
        message("chatStatus", "Message sent.");
    } catch (error) {
        message("chatStatus", error.message, true);
    } finally {
        updateControls();
    }
});

async function refreshPredictionTarget() {
    const request = ++state.predictionRequest;

    try {
        const target = await api(`${BASE}/predictions/next`);

        if (request !== state.predictionRequest) return;

        state.target = target;

        $("predictionTarget").textContent =
            `Innings ${target.innings} · Over ${target.over + 1}`;

        updateControls();
    } catch (error) {
        if (request !== state.predictionRequest) return;

        state.target = null;
        $("predictionTarget").textContent = error.message;
        updateControls();
    }
}

function schedulePredictionRefresh() {
    clearTimeout(state.predictionRefresh);

    state.predictionRefresh = setTimeout(
        refreshPredictionTarget,
        200
    );
}

function renderPredictions() {
    const container = $("myPredictions");
    const fragment = document.createDocumentFragment();

    if (!state.user || state.user.role !== "fan") {
        fragment.append(element("p", "Login as a fan to view predictions."));
    } else if (!state.predictions.length) {
        fragment.append(element("p", "No predictions submitted yet."));
    }

    for (const p of state.predictions.slice(0, 20)) {
        const item = element("div", null, "prediction-item");

        const status = p.isCancelled
            ? "Cancelled"
            : p.isScored
                ? `${p.points} points`
                : "Pending result";

        item.append(
            element("strong", `Innings ${p.innings} · Over ${p.over + 1}`),
            element("div", `Prediction: ${p.bucket} · ${status}`)
        );

        fragment.append(item);
    }

    container.replaceChildren(fragment);
    updateControls();
}

async function refreshMyPredictions() {
    if (state.user?.role !== "fan") {
        renderPredictions();
        return;
    }

    const token = state.token;

    try {
        const data = await api(`${BASE}/predictions`, {
            auth: true
        });

        if (token !== state.token) return;

        state.predictions = data.predictions || [];
        renderPredictions();
    } catch (error) {
        message("predictionStatus", error.message, true);
    }
}

$("predictionForm").addEventListener("submit", async event => {
    event.preventDefault();

    if (!state.target || state.user?.role !== "fan") return;

    const selected = document.querySelector(
        'input[name="bucket"]:checked'
    );

    if (!selected) return;

    const target = { ...state.target };

    state.predictionBusy = true;
    updateControls();

    message("predictionStatus", "Submitting prediction...");

    try {
        await api(`${BASE}/predictions`, {
            method: "POST",
            auth: true,
            body: {
                innings: target.innings,
                over: target.over,
                bucket: selected.value
            }
        });

        message("predictionStatus", "Prediction accepted.");
        await refreshMyPredictions();
    } catch (error) {
        message("predictionStatus", error.message, true);
    } finally {
        state.predictionBusy = false;
        await refreshPredictionTarget();
        updateControls();
    }
});

for (const button of document.querySelectorAll(".question")) {
    button.addEventListener("click", () => {
        $("question").value = button.dataset.question;
        $("question").focus();
    });
}

$("askForm").addEventListener("submit", async event => {
    event.preventDefault();

    if (!state.user) return;

    const question = $("question").value.trim();

    if (!question) return;

    $("askButton").disabled = true;
    message("answer", "AI is checking the recorded match data...");

    try {
        const data = await api(`${BASE}/ask`, {
            method: "POST",
            auth: true,
            body: { question }
        });

        message("answer", data.answer || "No answer available.");
    } catch (error) {
        message("answer", error.message, true);
    } finally {
        updateControls();
    }
});

function mergeSummary(summary) {
    state.summaries.set(summary.innings, summary);
}

function renderSummaries() {
    const container = $("summaryList");
    const fragment = document.createDocumentFragment();

    const summaries = [...state.summaries.values()]
        .sort((a, b) => b.innings - a.innings)
        .slice(0, 10);

    if (!summaries.length) {
        fragment.append(element(
            "p",
            "AI highlights will appear after an innings is completed."
        ));
    }

    for (const summary of summaries) {
        const item = element("article", null, "summary-item");
        item.append(element("h3", `Innings ${summary.innings}`));

        const list = element("ul");

        for (const line of summary.highlights || []) {
            list.append(element("li", line));
        }

        item.append(list);
        fragment.append(item);
    }

    container.replaceChildren(fragment);
}

async function refreshSummaries() {
    const data = await api(`${BASE}/summaries`);

    for (const summary of data.summaries || []) {
        mergeSummary(summary);
    }

    renderSummaries();
}

async function refreshPanels() {
    const panels = [
        [refreshLeaderboard, "Leaderboard"],
        [refreshChat, "Chat"],
        [refreshPredictionTarget, "Predictions"],
        [refreshMyPredictions, "My predictions"],
        [refreshSummaries, "Innings summaries"]
    ];

    const results = await Promise.allSettled(
        panels.map(([fn]) => fn())
    );

    const failed = results.flatMap((result, i) =>
        result.status === "rejected" ? [panels[i][1]] : []
    );

    if (failed.length) {
        notice(`Could not refresh: ${failed.join(", ")}. Retrying on reconnect.`);
    }
}

function handleSocketEvent(data) {
    switch (data.type) {
        case "ball": {
            const seq = Number(data.seq);

            if (seq <= state.lastSeq) {
                mergeBall(data);
                renderBalls();
                return;
            }

            if (seq !== state.lastSeq + 1) {
                notice("Delivery gap detected. Recovering missed balls...");
                state.socket?.close(4000, "Sequence gap");
                return;
            }

            mergeBall(data);
            state.lastSeq = seq;

            renderScore(data);
            renderBalls();

            schedulePredictionRefresh();
            break;
        }

        case "commentary": {
            const ball = state.balls.get(Number(data.seq));

            if (ball) {
                ball.commentary = data.commentary;
                ball.isAiCommentary = data.isAiCommentary;
                renderBalls();
            }

            break;
        }

        case "leaderboard":
            renderLeaderboard(data.leaderboard || []);
            refreshMyPredictions();
            break;

        case "chat":
            mergeChat(data);
            renderChat();
            break;

        case "innings_summary":
            mergeSummary(data);
            renderSummaries();
            break;
    }
}

function scheduleReconnect() {
    if (state.reconnectTimer) return;

    const delay = state.retryDelay;

    state.retryDelay = Math.min(delay * 2, 15000);

    state.reconnectTimer = setTimeout(() => {
        state.reconnectTimer = null;

        if (state.started) {
            connectSocket();
        } else {
            initialize();
        }
    }, delay);
}

function connectSocket() {
    if (state.socket &&
        (state.socket.readyState === WebSocket.OPEN ||
            state.socket.readyState === WebSocket.CONNECTING)) {
        return;
    }

    const protocol =
        location.protocol === "https:" ? "wss:" : "ws:";

    const url =
        `${protocol}//${location.host}/ws?matchId=${MATCH_ID}&since=${state.lastSeq}`;

    setConnection(false, "Connecting...");

    const socket = new WebSocket(url);
    state.socket = socket;

    socket.addEventListener("open", async () => {
        if (state.socket !== socket) return;

        state.retryDelay = 1000;
        setConnection(true, "● Connected");
        notice("");

        const results = await Promise.allSettled([
            refreshRecentBalls(),
            refreshPanels()
        ]);

        if (results.some(r => r.status === "rejected")) {
            notice("Some data could not be refreshed.");
        }
    });

    socket.addEventListener("message", event => {
        if (state.socket !== socket) return;

        try {
            handleSocketEvent(JSON.parse(event.data));
        } catch {
            notice("An invalid live update was received.");
        }
    });

    socket.addEventListener("error", () => {
        if (state.socket !== socket) return;

        setConnection(false, "Connection error");
    });

    socket.addEventListener("close", () => {
        if (state.socket !== socket) return;

        state.socket = null;
        setConnection(false, "Reconnecting...");
        showOfflineScore();
        notice("Connection interrupted. Recovering automatically.");
        scheduleReconnect();
    });
}

async function initialize() {
    setConnection(false, "Loading...");

    try {
        const match = await api(BASE);
        renderScore(match);

        const since = Math.max(0, match.lastSeq - 50);
        const data = await api(`${BASE}/balls?since=${since}`);

        const balls = (data.balls || [])
            .sort((a, b) => a.seq - b.seq);

        state.lastSeq = since;

        for (const ball of balls) {
            if (ball.seq !== state.lastSeq + 1) {
                throw new Error("Unable to load a continuous delivery history.");
            }

            mergeBall(ball);
            state.lastSeq = ball.seq;
            renderScore(ball);
        }

        renderBalls();
        state.started = true;
        connectSocket();

    } catch (error) {
        showOfflineScore();
        notice(`Unable to load match: ${error.message}`);
        setConnection(false, "Retrying...");
        scheduleReconnect();
    }
}

window.addEventListener("online", () => {
    if (state.reconnectTimer) {
        clearTimeout(state.reconnectTimer);
        state.reconnectTimer = null;
    }

    if (state.started) {
        connectSocket();
    } else {
        initialize();
    }
});

window.addEventListener("offline", () => {
    setConnection(false, "Offline");
    showOfflineScore();
    notice("Internet or network connection unavailable.");
    state.socket?.close();
});

restoreSession();
initialize();
