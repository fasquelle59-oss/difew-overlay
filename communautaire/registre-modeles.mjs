import { Worker, isMainThread, parentPort, workerData } from 'node:worker_threads';
import { DatabaseSync } from 'node:sqlite';
import { evolve, modelKey } from './evolution.mjs';

const day = 86_400_000;
const identifier = key => [key.patch, key.mode, key.round, key.target].join('/');

export function modelRegistry(db) {
    db.exec(
        'CREATE TABLE IF NOT EXISTS model_state (id TEXT PRIMARY KEY, patch TEXT NOT NULL, mode TEXT NOT NULL, state TEXT NOT NULL) STRICT;' +
        'CREATE INDEX IF NOT EXISTS model_scope ON model_state(patch,mode);' +
        'CREATE TABLE IF NOT EXISTS model_epoch (id INTEGER PRIMARY KEY CHECK(id=1), revision INTEGER NOT NULL) STRICT;' +
        'INSERT OR IGNORE INTO model_epoch VALUES(1,0);'
    );
    const get = db.prepare('SELECT state FROM model_state WHERE id=?');
    const set = db.prepare('INSERT INTO model_state VALUES(?,?,?,?) ON CONFLICT(id) DO UPDATE SET state=excluded.state');
    const revision = db.prepare('SELECT revision FROM model_epoch WHERE id=1');
    const advance = db.prepare('UPDATE model_epoch SET revision=revision+1 WHERE id=1');
    const withdraw = db.prepare("UPDATE model_state SET state=json_object('testedThrough',json_extract(state,'$.testedThrough')) WHERE patch=? AND mode=?");
    const expireActive = db.prepare("UPDATE model_state SET state=json_set(state,'$.active',NULL) WHERE json_extract(state,'$.active.sourceSince')<?");
    const expirePrevious = db.prepare("UPDATE model_state SET state=json_set(state,'$.previous',NULL) WHERE json_extract(state,'$.previous.sourceSince')<?");
    return {
        get: key => JSON.parse(get.get(identifier(key))?.state ?? '{}'),
        set: (key, state) => set.run(identifier(key), key.patch, key.mode, JSON.stringify(state)),
        revision: () => revision.get().revision,
        advance: () => advance.run(),
        invalidate: scopes => {
            for (const { patch, mode } of scopes) withdraw.run(patch, mode);
            advance.run();
        },
        expire: cutoff => {
            expireActive.run(cutoff);
            expirePrevious.run(cutoff);
            advance.run();
        }
    };
}

export function cycle(db, { retention = 60, now = Date.now(), rounds = [5, 8, 11], limits } = {}) {
    const registry = modelRegistry(db);
    const revision = registry.revision();
    const cutoff = now - retention * day;
    const scopes = db.prepare('SELECT DISTINCT patch, mode FROM game WHERE received>=? AND snapshots IS NOT NULL ' +
        'GROUP BY patch,mode ORDER BY MAX(received) DESC LIMIT 8').all(cutoff);
    const query = db.prepare('SELECT member,id,patch,mode,played,received,place,snapshots FROM (' +
        'SELECT member,id,patch,mode,played,received,place,snapshots,' +
        'ROW_NUMBER() OVER (PARTITION BY member ORDER BY played DESC, received DESC, id) AS contribution ' +
        'FROM game WHERE patch=? AND mode=? AND received>=? AND snapshots IS NOT NULL) ' +
        'WHERE contribution<=24 ORDER BY played DESC LIMIT 10000');
    const changes = [];
    for (const { patch, mode } of scopes) {
        const rows = query.all(patch, mode, cutoff);
        for (const round of rounds)
            for (const target of ['first', 'upper']) {
                const key = modelKey(patch, mode, round, target);
                if (!key) continue;
                changes.push([key, evolve(rows, key, registry.get(key), { retention, now, limits })]);
            }
    }

    db.exec('BEGIN IMMEDIATE');
    try {
        if (registry.revision() !== revision) {
            db.exec('ROLLBACK');
            return { status: 'resample' };
        }
        for (const [key, state] of changes) registry.set(key, state);
        if (changes.length > 0) registry.advance();
        db.exec('COMMIT');
        return { status: 'evaluated', checked: changes.length };
    } catch (error) {
        db.exec('ROLLBACK');
        throw error;
    }
}

export function runScheduledModels(server, { database, retention, interval }) {
    let task;
    const start = () => {
        if (task || !server.listening) return;
        const worker = new Worker(new URL(import.meta.url), {
            workerData: { database, retention },
            resourceLimits: { maxOldGenerationSizeMb: 160 }
        });
        task = worker;
        worker.on('error', () => { console.error('Évaluation des modèles interrompue.'); });
        worker.once('exit', () => { if (task === worker) task = null; });
        worker.unref();
    };
    const timer = setInterval(start, interval);
    timer.unref();
    server.once('listening', start);
    server.once('close', () => {
        clearInterval(timer);
        if (task) void task.terminate();
    });
}

if (!isMainThread && workerData?.database) {
    const db = new DatabaseSync(workerData.database);
    try {
        db.exec('PRAGMA busy_timeout=1000');
        const result = cycle(db, { retention: workerData.retention });
        parentPort.postMessage(result);
    } finally { db.close(); }
}
