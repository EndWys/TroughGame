// Structural and consistency checks for .ai/features/<feature>/state.yaml (schema 2).
// Includes a small YAML-subset parser for the compact state format: block mappings and lists,
// flow {a: b} / [a, b], quoted and plain scalars, | and > block scalars. No YAML dependency.

import fs from 'node:fs';
import path from 'node:path';

// ---------- YAML subset ----------

function stripComment(line) {
  let q = null;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) { if (c === q) q = null; continue; }
    if (c === '"' || c === "'") { q = c; continue; }
    if (c === '#' && (i === 0 || /\s/.test(line[i - 1]))) return line.slice(0, i);
  }
  return line;
}

function scalar(raw) {
  const v = raw.trim();
  if (v === '' || v === '~' || v === 'null') return null;
  if (v === 'true') return true;
  if (v === 'false') return false;
  if (/^-?\d+$/.test(v)) return Number(v);
  if (v.startsWith("'")) {
    if (!/'$/.test(v) || v.length < 2) throw new Error(`unterminated quote: ${v}`);
    return v.slice(1, -1).replace(/''/g, "'");
  }
  if (v.startsWith('"')) {
    if (!/"$/.test(v) || v.length < 2) throw new Error(`unterminated quote: ${v}`);
    return JSON.parse(v);
  }
  if (v.startsWith('{') || v.startsWith('[')) return flow(v);
  return v;
}

function flow(text) {
  let i = 0;
  const ws = () => { while (i < text.length && /\s/.test(text[i])) i++; };
  const atom = (stops) => {
    ws();
    if (text[i] === '{' || text[i] === '[') return value();
    let q = null; const start = i;
    while (i < text.length) {
      const c = text[i];
      if (q) { if (c === q) q = null; i++; continue; }
      if (c === '"' || c === "'") { q = c; i++; continue; }
      if (stops.includes(c)) break;
      i++;
    }
    return scalar(text.slice(start, i));
  };
  const value = () => {
    ws();
    if (text[i] === '[') {
      i++; const arr = []; ws();
      if (text[i] === ']') { i++; return arr; }
      for (;;) {
        arr.push(atom(',]')); ws();
        if (text[i] === ',') { i++; continue; }
        if (text[i] === ']') { i++; return arr; }
        throw new Error(`bad flow list: ${text}`);
      }
    }
    if (text[i] === '{') {
      i++; const obj = {}; ws();
      if (text[i] === '}') { i++; return obj; }
      for (;;) {
        ws(); const ks = i;
        while (i < text.length && text[i] !== ':' && text[i] !== '}') i++;
        if (text[i] !== ':') throw new Error(`bad flow mapping: ${text}`);
        const key = String(scalar(text.slice(ks, i))); i++;
        obj[key] = atom(',}'); ws();
        if (text[i] === ',') { i++; continue; }
        if (text[i] === '}') { i++; return obj; }
        throw new Error(`bad flow mapping: ${text}`);
      }
    }
    return atom(',]}');
  };
  const out = value(); ws();
  if (i !== text.length) throw new Error(`trailing text in flow value: ${text}`);
  return out;
}

export function parseYaml(text) {
  const raw = String(text).replace(/^﻿/, '').split(/\r?\n/);
  const lines = [];
  for (let n = 0; n < raw.length; n++) {
    if (/\t/.test(raw[n].match(/^\s*/)[0])) throw new Error(`line ${n + 1}: tab indentation`);
    const body = stripComment(raw[n]).replace(/\s+$/, '');
    lines.push({ n: n + 1, indent: raw[n].match(/^ */)[0].length, body, rawLine: raw[n] });
  }
  let pos = 0;
  const skip = () => { while (pos < lines.length && lines[pos].body.trim() === '') pos++; };

  function blockScalar(parentIndent, folded) {
    const parts = []; let ind = null;
    while (pos < lines.length) {
      const l = lines[pos];
      if (l.rawLine.trim() === '') { parts.push(''); pos++; continue; }
      if (l.indent <= parentIndent) break;
      if (ind === null) ind = l.indent;
      parts.push(l.rawLine.slice(ind)); pos++;
    }
    while (parts.length && parts[parts.length - 1] === '') parts.pop();
    return folded ? parts.join(' ') : parts.join('\n');
  }

  function valueAfter(rest, indent) {
    const v = rest.trim();
    if (v === '|' || v === '>' || v === '|-' || v === '>-') return blockScalar(indent, v.startsWith('>'));
    if (v !== '') return scalar(v);
    skip();
    if (pos < lines.length && lines[pos].indent > indent) return node(lines[pos].indent);
    if (pos < lines.length && lines[pos].indent === indent && lines[pos].body.trim().startsWith('- ')) return node(indent);
    return null;
  }

  function node(indent) {
    skip();
    const first = lines[pos];
    if (first.body.trim().startsWith('-')) {
      const arr = [];
      while (pos < lines.length) {
        skip(); if (pos >= lines.length) break;
        const l = lines[pos];
        if (l.indent !== indent || !/^\s*-(\s|$)/.test(l.body)) break;
        const rest = l.body.trim().slice(1);
        const m = rest.match(/^\s*([^\s'"{\[][^:]*?):(\s+.*|)$/);
        if (m) {
          // "- key: value" starts a mapping item whose other keys are indented further.
          const itemIndent = l.indent + 1 + rest.match(/^\s*/)[0].length;
          lines[pos] = { ...l, indent: itemIndent, body: ' '.repeat(itemIndent) + rest.trim() };
          arr.push(node(itemIndent));
        } else {
          pos++;
          arr.push(valueAfter(rest, indent));
        }
      }
      return arr;
    }
    const obj = {};
    while (pos < lines.length) {
      skip(); if (pos >= lines.length) break;
      const l = lines[pos];
      if (l.indent < indent) break;
      if (l.indent > indent) throw new Error(`line ${l.n}: unexpected indentation`);
      const m = l.body.trim().match(/^([^\s'"{\[][^:]*?|'[^']*'|"[^"]*"):(\s+.*|)$/);
      if (!m) throw new Error(`line ${l.n}: expected "key: value"`);
      const key = String(scalar(m[1]));
      if (Object.prototype.hasOwnProperty.call(obj, key)) throw new Error(`line ${l.n}: duplicate key ${key}`);
      pos++;
      try { obj[key] = valueAfter(m[2], indent); }
      catch (e) { throw new Error(/^line \d+/.test(e.message) ? e.message : `line ${l.n}: ${e.message}`); }
    }
    return obj;
  }

  skip();
  if (pos >= lines.length) return {};
  const out = node(lines[pos].indent);
  skip();
  if (pos < lines.length) throw new Error(`line ${lines[pos].n}: unexpected content`);
  return out;
}

// ---------- rules ----------

export const STAGES = ['requirements', 'planning', 'architecture', 'implementation', 'review',
  'verification', 'manual_check', 'acceptance', 'notion_finalization', 'retrospective', 'complete'];
const SUBTASK_STAGES = ['architecture', 'implementation', 'review', 'verification'];
const BUILD_STAGES = ['architecture', 'implementation']; // per subtask
const GATE_STAGES = ['review', 'verification']; // per milestone (per subtask only in older records)
const MS = /^MS-\d{2,}$/;
// [subtasks, milestones] per task class; exceeding needs the developer's accepted reason.
const LIMITS = { S: [1, 1], M: [3, 1], L: [6, 2], XL: [12, 5] };
const OVERALL = ['in_progress', 'waiting_for_approval', 'blocked', 'complete'];
const RESULT = ['pending', 'in_progress', 'waiting_for_approval', 'blocked', 'complete',
  'agent_passed', 'agent_failed', 'pending_developer', 'accepted', 'not_applicable'];
const DONE = ['accepted', 'agent_passed', 'complete', 'not_applicable'];
// Manual mode: these stages end only with the developer's acceptance.
const MANUAL_ACCEPTED = new Set(['requirements', 'planning', 'acceptance', 'architecture', 'review', 'verification']);
const ACCEPTED = ['accepted', 'not_applicable'];
const CASE = ['pending', 'pending_developer', 'agent_passed', 'agent_failed', 'inconclusive', 'passed', 'failed'];
const CHECK = ['passed', 'failed', 'not_run', 'unavailable'];
const SEVERITY = ['P0', 'P1', 'P2', 'P3'];
const DECISION = ['pending', 'fix', 'reject', 'defer'];
const FINDING = ['open', 'fixed', 'rejected', 'deferred'];
const REMARK_CLASS = ['defect', 'misread', 'new'];
const REMARK_STATUS = ['open', 'fixed', 'confirmed', 'split'];
const INPUT = ['I1', 'I2', 'I3'];
const CASE_OWNER = ['agent', 'developer'];
const FEAT = /^FEAT-\d{2,}$/;

const isMap = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const empty = (v) => v === null || v === undefined || String(v).trim() === '';

/** Returns { errors: string[], warnings: string[], schema } for parsed state. */
export function validateState(s, { folder, own = s } = {}) {
  const errors = []; const warnings = [];
  const err = (m) => errors.push(m); const warn = (m) => warnings.push(m);
  if (!isMap(s)) return { errors: ['state is not a mapping'], warnings, schema: null };
  const schema = Number(s.schema_version);
  const oneOf = (where, v, list) => { if (!list.includes(v)) err(`${where}: "${v}" is not one of ${list.join(' | ')}`); };

  if (s.workflow !== 'unity-feature-development-v2') err(`workflow: expected unity-feature-development-v2, got "${s.workflow}"`);
  if (empty(s.feature)) err('feature: missing feature ID');
  else if (folder && String(s.feature) !== folder) err(`feature: "${s.feature}" does not match folder "${folder}"`);
  oneOf('stage', s.stage, STAGES);
  oneOf('status', s.status, OVERALL);

  if (schema !== 2) { err(`schema_version: expected 2, got "${s.schema_version}"`); return { errors, warnings, schema }; }

  oneOf('mode', s.mode, ['manual', 'automatic']);
  oneOf('task_class', s.task_class, ['S', 'M', 'L', 'XL']);
  if (empty(s.mode_authorization)) err('mode_authorization: missing the developer quote or message reference for mode and class');
  if (s.checkpoints !== undefined && !Array.isArray(s.checkpoints)) err('checkpoints: must be a list');

  // next action
  const na = s.next_action;
  if (!isMap(na)) err('next_action: missing mapping with owner and description');
  else {
    oneOf('next_action.owner', na.owner, ['agent', 'developer']);
    if (empty(na.description)) err('next_action.description: empty');
    if (s.status === 'waiting_for_approval' && na.owner !== 'developer') err('next_action.owner: must be developer while status is waiting_for_approval');
  }
  if (s.status === 'blocked' && empty(s.blocker)) err('blocker: status is blocked but no blocker reason is recorded');

  // feature-level results
  const results = isMap(s.results) ? s.results : (err('results: missing mapping'), {});
  for (const [k, r] of Object.entries(results)) {
    if (!['requirements', 'planning', 'manual_check', 'acceptance', 'notion_finalization', 'retrospective'].includes(k)) {
      err(`results.${k}: unknown result key`); continue;
    }
    checkResult(`results.${k}`, r);
  }
  function checkResult(where, r) {
    if (!isMap(r)) { err(`${where}: must be a mapping with status`); return; }
    oneOf(`${where}.status`, r.status, RESULT);
    if (r.status === 'accepted' && empty(r.source)) err(`${where}: accepted without source (the developer's acceptance basis)`);
    if (r.status === 'not_applicable' && empty(r.source) && empty(r.summary)) err(`${where}: not_applicable without a recorded basis`);
    if (r.status === 'agent_passed' && s.mode === 'manual' && !/review|verification|checks/.test(where)) {
      warn(`${where}: agent_passed in manual mode; manual documents need developer acceptance`);
    }
  }
  const rs = (k) => (isMap(results[k]) ? results[k].status : undefined);
  const mc = rs('manual_check');
  if (s.mode === 'manual' && mc && !['not_applicable', 'pending'].includes(mc)) err(`results.manual_check: "${mc}" in manual mode; expected not_applicable`);
  if (s.mode === 'automatic' && mc === 'not_applicable') err('results.manual_check: not_applicable in automatic mode');

  // stage order
  const stageIdx = STAGES.indexOf(s.stage);
  const manualGate = (k) => s.mode === 'manual' && MANUAL_ACCEPTED.has(k);
  const doneFor = (k) => (manualGate(k) ? ACCEPTED : DONE);
  const expected = (k) => (manualGate(k) ? 'accepted (manual mode)' : 'accepted or agent_passed');
  const needDone = (k, upto) => {
    if (stageIdx > STAGES.indexOf(upto) && !doneFor(k).includes(rs(k))) err(`stage ${s.stage}: results.${k} is "${rs(k) ?? 'missing'}", expected ${expected(k)} first`);
  };
  needDone('requirements', 'requirements');
  needDone('planning', 'planning');
  if (s.mode === 'automatic') needDone('manual_check', 'manual_check');
  needDone('acceptance', 'acceptance');
  needDone('notion_finalization', 'notion_finalization');
  needDone('retrospective', 'retrospective');
  if (s.mode === 'manual' && s.stage === 'manual_check') err('stage manual_check: only automatic mode has this stage');
  if (s.task_class === 'L' || s.task_class === 'XL') {
    if (DONE.includes(rs('requirements')) && rs('requirements') !== 'accepted') err(`results.requirements: class ${s.task_class} requires developer acceptance, got "${rs('requirements')}"`);
  }
  if (s.stage === 'complete' && s.status !== 'complete') err('status: stage is complete but status is not');

  // subtasks and milestones
  const subtasks = s.subtasks ?? {};
  if (!isMap(subtasks)) err('subtasks: must be a mapping of FEAT-* IDs');
  const ids = isMap(subtasks) ? Object.keys(subtasks) : [];
  const milestones = s.milestones ?? {};
  if (!isMap(milestones)) err('milestones: must be a mapping of MS-* IDs');
  const msIds = isMap(milestones) ? Object.keys(milestones).sort((a, b) => a.localeCompare(b, 'en', { numeric: true })) : [];
  // Records from before milestones carry review and verification on the subtask itself.
  const ownGates = (id) => GATE_STAGES.every((st) => subtasks[id]?.[st] !== undefined);
  const members = (m) => (Array.isArray(milestones[m]?.subtasks) ? milestones[m].subtasks.map(String) : []);
  const milestoneOf = (id) => msIds.find((m) => members(m).includes(id));
  const limit = LIMITS[s.task_class];
  if (limit && ids.length > limit[0]) warn(`subtasks: class ${s.task_class} plans up to ${limit[0]}, found ${ids.length}`);
  if (limit && msIds.length > limit[1]) warn(`milestones: class ${s.task_class} plans up to ${limit[1]}, found ${msIds.length}`);
  if (stageIdx > STAGES.indexOf('planning') && ids.length === 0) err(`subtasks: stage ${s.stage} but no planned subtasks are recorded`);

  const cur = s.current_subtask;
  const curMs = s.current_milestone;
  const ownGateStage = GATE_STAGES.includes(s.stage) && !empty(cur) && ids.includes(String(cur)) && ownGates(String(cur));
  if (BUILD_STAGES.includes(s.stage) || (GATE_STAGES.includes(s.stage) && empty(curMs))) {
    if (empty(cur)) err(`current_subtask: required at stage ${s.stage}`);
    else if (!ids.includes(String(cur))) err(`current_subtask: "${cur}" is not in subtasks`);
    else if (GATE_STAGES.includes(s.stage) && !ownGateStage) err(`current_milestone: required at stage ${s.stage}`);
  } else if (GATE_STAGES.includes(s.stage) && !msIds.includes(String(curMs))) {
    err(`current_milestone: "${curMs}" is not in milestones`);
  }

  const allCases = [];
  const expectedFor = (st) => (manualGate(st) ? 'accepted (manual mode)' : 'done');
  function checkList(at, t) {
    if (t.checks === undefined) return;
    if (!Array.isArray(t.checks)) { err(`${at}.checks: must be a list`); return; }
    t.checks.forEach((c, i) => {
      if (!isMap(c) || empty(c.name)) { err(`${at}.checks[${i}]: needs name and status`); return; }
      oneOf(`${at}.checks[${c.name}].status`, c.status, CHECK);
    });
  }
  function checkReview(at, id, review) {
    if (!isMap(review)) return;
    if (review.round !== undefined && !(Number.isInteger(review.round) && review.round >= 0)) err(`${at}.review.round: must be a non-negative integer`);
    if (s.mode === 'automatic' && review.round > 2) err(`${at}.review.round: ${review.round} rounds; automatic allows at most 2 (mandatory stop)`);
    const findings = review.findings ?? {};
    if (!isMap(findings)) { err(`${at}.review.findings: must be a mapping`); return; }
    for (const [fid, f] of Object.entries(findings)) {
      const fa = `${at}.review.findings.${fid}`;
      if (!fid.startsWith(`${id}-REV-`)) err(`${fa}: ID must start with ${id}-REV-`);
      if (!isMap(f)) { err(`${fa}: must be a mapping`); continue; }
      oneOf(`${fa}.severity`, f.severity, SEVERITY);
      if (f.decision !== undefined) oneOf(`${fa}.decision`, f.decision, DECISION);
      oneOf(`${fa}.status`, f.status, FINDING);
      if (DONE.includes(review.status) && f.status === 'open' && ['P0', 'P1', 'P2'].includes(f.severity)) {
        err(`${fa}: open ${f.severity} while review is "${review.status}"`);
      }
    }
  }
  function checkVerification(at, id, ver) {
    if (!isMap(ver) || ver.cases === undefined) return;
    if (!isMap(ver.cases)) { err(`${at}.verification.cases: must be a mapping`); return; }
    for (const [cid, c] of Object.entries(ver.cases)) {
      const ca = `${at}.verification.cases.${cid}`;
      if (!/^CASE-\d{2,}$/.test(cid)) err(`${ca}: ID must look like CASE-01`);
      if (!isMap(c)) { err(`${ca}: must be a mapping`); continue; }
      oneOf(`${ca}.status`, c.status, CASE);
      if (c.owner !== undefined) oneOf(`${ca}.owner`, c.owner, CASE_OWNER);
      if (c.owner === 'agent' && c.status === 'pending_developer') err(`${ca}: pending_developer on an agent case; hand it to the developer with owner: developer`);
      if (c.status === 'agent_passed') {
        if (!INPUT.includes(c.input_level)) err(`${ca}: agent_passed needs input_level I1 | I2 | I3`);
        if (empty(c.evidence)) err(`${ca}: agent_passed needs an evidence path`);
      }
      if (['agent_failed', 'inconclusive'].includes(c.status) && empty(c.evidence)) err(`${ca}: ${c.status} needs an evidence path`);
      if (['passed', 'failed'].includes(c.status) && empty(c.source)) err(`${ca}: ${c.status} needs the developer's result as source`);
      allCases.push([`${id}.${cid}`, c]);
    }
    if (DONE.includes(ver.status)) {
      // agent cases close with agent_passed; developer cases (feel, keyboard/mouse UI, visuals; owner missing
      // means developer) are passed by the developer or wait for the final developer playtest.
      const open = Object.entries(ver.cases).filter(([, c]) => isMap(c) && (c.owner === 'agent'
        ? !['agent_passed', 'passed'].includes(c.status)
        : !['passed', 'pending_developer'].includes(c.status))).map(([k]) => k);
      if (open.length) err(`${at}.verification: "${ver.status}" while cases are open: ${open.join(', ')}`);
    }
  }

  for (const id of ids) {
    const t = subtasks[id]; const at = `subtasks.${id}`;
    if (!FEAT.test(id)) err(`${at}: ID must look like FEAT-01`);
    if (!isMap(t)) { err(`${at}: must be a mapping`); continue; }
    const stages = ownGates(id) ? SUBTASK_STAGES : BUILD_STAGES;
    for (const st of SUBTASK_STAGES) {
      if (t[st] === undefined) { if (stages.includes(st)) err(`${at}.${st}: missing`); continue; }
      checkResult(`${at}.${st}`, t[st]);
    }
    if (!ownGates(id) && stageIdx > STAGES.indexOf('planning') && !milestoneOf(id)) err(`${at}: not listed in any milestone`);
    // order inside a subtask: a later stage cannot be done before an earlier one
    for (let i = 1; i < stages.length; i++) {
      const prev = t[stages[i - 1]]?.status; const now = t[stages[i]]?.status;
      if (DONE.includes(now) && now !== 'not_applicable' && !doneFor(stages[i - 1]).includes(prev)) err(`${at}.${stages[i]}: "${now}" while ${stages[i - 1]} is "${prev}"`);
    }
    if (String(cur) === id && (BUILD_STAGES.includes(s.stage) || ownGateStage)) {
      for (const st of SUBTASK_STAGES.slice(0, SUBTASK_STAGES.indexOf(s.stage))) {
        if (!doneFor(st).includes(t[st]?.status)) err(`stage ${s.stage}: ${at}.${st} is "${t[st]?.status}", expected ${expectedFor(st)} first`);
      }
    }
    checkList(at, t);
    checkReview(at, id, t.review);
    checkVerification(at, id, t.verification);
  }

  const listed = new Set();
  for (const id of msIds) {
    const m = milestones[id]; const at = `milestones.${id}`;
    if (!MS.test(id)) err(`${at}: ID must look like MS-01`);
    if (!isMap(m)) { err(`${at}: must be a mapping`); continue; }
    if (members(id).length === 0) err(`${at}.subtasks: must list its FEAT-* IDs`);
    for (const f of members(id)) {
      if (!ids.includes(f)) err(`${at}.subtasks: "${f}" is not in subtasks`);
      else if (listed.has(f)) err(`${at}.subtasks: "${f}" is already in another milestone`);
      listed.add(f);
    }
    for (const st of GATE_STAGES) {
      if (m[st] === undefined) { err(`${at}.${st}: missing`); continue; }
      checkResult(`${at}.${st}`, m[st]);
    }
    if (DONE.includes(m.review?.status) && m.review.status !== 'not_applicable') {
      const unbuilt = members(id).filter((f) => ids.includes(f) && !doneFor('implementation').includes(subtasks[f]?.implementation?.status));
      if (unbuilt.length) err(`${at}.review: "${m.review.status}" while implementation is not done: ${unbuilt.join(', ')}`);
    }
    if (DONE.includes(m.verification?.status) && m.verification.status !== 'not_applicable' && !doneFor('review').includes(m.review?.status)) {
      err(`${at}.verification: "${m.verification.status}" while review is "${m.review?.status}"`);
    }
    if (String(curMs) === id && GATE_STAGES.includes(s.stage)) {
      for (const f of members(id)) {
        for (const st of BUILD_STAGES) if (ids.includes(f) && !doneFor(st).includes(subtasks[f]?.[st]?.status)) err(`stage ${s.stage}: subtasks.${f}.${st} is "${subtasks[f]?.[st]?.status}", expected ${expectedFor(st)} first`);
      }
      if (s.stage === 'verification' && !doneFor('review').includes(m.review?.status)) err(`stage verification: ${at}.review is "${m.review?.status}", expected ${expectedFor('review')} first`);
    }
    checkList(at, m);
    checkReview(at, id, m.review);
    checkVerification(at, id, m.verification);
  }

  // a later milestone is built only after the earlier ones passed their gates
  const needClosed = (upto) => {
    for (const id of msIds.slice(0, upto)) {
      for (const st of GATE_STAGES) {
        const status = milestones[id]?.[st]?.status;
        if (!doneFor(st).includes(status)) err(`stage ${s.stage}: milestones.${id}.${st} is "${status}", expected ${expectedFor(st)} first`);
      }
    }
  };
  // details of an earlier milestone belong in state-closed.yaml once a later one is in work (`own`: state.yaml alone)
  const workMs = GATE_STAGES.includes(s.stage) ? String(curMs) : milestoneOf(String(cur));
  if (BUILD_STAGES.includes(s.stage) || GATE_STAGES.includes(s.stage)) {
    for (const id of msIds.slice(0, Math.max(msIds.indexOf(workMs), 0))) {
      if (movable(own, id).length) warn(`milestones.${id}: finished; move its details with node ./Tools/AI/Close-Milestone.mjs ${s.feature} ${id} (it skips entries written on one line: put them in block style first)`);
    }
  }
  if (BUILD_STAGES.includes(s.stage)) needClosed(Math.max(msIds.indexOf(milestoneOf(String(cur))), 0));
  if (GATE_STAGES.includes(s.stage) && !empty(curMs) && msIds.includes(String(curMs))) needClosed(msIds.indexOf(String(curMs)));
  if (stageIdx > STAGES.indexOf('verification')) needClosed(msIds.length);
  if (DONE.includes(rs('acceptance'))) {
    const waiting = allCases.filter(([, c]) => c.status === 'pending_developer').map(([k]) => k);
    if (waiting.length) err(`results.acceptance: "${rs('acceptance')}" while cases wait for the developer playtest: ${waiting.join(', ')}`);
  }

  // rework
  if (s.rework !== undefined) {
    if (!isMap(s.rework)) err('rework: must be a mapping');
    else {
      const round = s.rework.round ?? 0;
      if (!(Number.isInteger(round) && round >= 0)) err('rework.round: must be a non-negative integer');
      if (round >= 3) warn(`rework.round ${round}: the third round returns to requirements (escalation)`);
      const remarks = s.rework.remarks ?? {};
      if (!isMap(remarks)) err('rework.remarks: must be a mapping');
      else {
        let misread = 0;
        for (const [rid, r] of Object.entries(remarks)) {
          const ra = `rework.remarks.${rid}`;
          if (!/^RW-\d{2,}$/.test(rid)) err(`${ra}: ID must look like RW-01`);
          if (!isMap(r)) { err(`${ra}: must be a mapping`); continue; }
          if (empty(r.quote)) err(`${ra}: quote (verbatim remark) is empty`);
          oneOf(`${ra}.class`, r.class, REMARK_CLASS);
          oneOf(`${ra}.status`, r.status, REMARK_STATUS);
          if (r.class === 'misread') misread++;
        }
        if (misread >= 2) warn(`rework: ${misread} misread remarks; the second misread returns to requirements (escalation)`);
      }
    }
  }
  return { errors, warnings, schema };
}

// ---------- closed milestones ----------

const RESULT_KEYS = ['status', 'source', 'summary', 'round'];
const KEEP = { subtasks: ['base_commit', 'commit'], milestones: ['subtasks', 'base_commit', 'commit'] };
const staysOpen = { findings: (f) => f?.status === 'open', cases: (c) => !['agent_passed', 'passed'].includes(c?.status) };

/** Paths (key arrays) of a milestone's and its subtasks' details that belong in state-closed.yaml. */
export function movable(s, ms) {
  const out = [];
  const entry = (group, id) => {
    const e = s?.[group]?.[id];
    if (!isMap(e)) return;
    for (const [k, v] of Object.entries(e)) {
      if (KEEP[group].includes(k)) continue;
      if (!SUBTASK_STAGES.includes(k)) { out.push([group, id, k]); continue; }
      if (!isMap(v)) continue;
      for (const [d, x] of Object.entries(v)) {
        if (RESULT_KEYS.includes(d)) continue;
        if (staysOpen[d] && isMap(x)) { for (const [i, item] of Object.entries(x)) if (!staysOpen[d](item)) out.push([group, id, k, d, i]); }
        else out.push([group, id, k, d]);
      }
    }
  };
  const members = s?.milestones?.[ms]?.subtasks;
  for (const f of Array.isArray(members) ? members : []) entry('subtasks', String(f));
  entry('milestones', ms);
  return out;
}

/** The full record: closed details with state.yaml on top. The same finding or case in state.yaml replaces the closed one. */
export function mergeClosed(closed, state, key = '') {
  if (Array.isArray(closed) && Array.isArray(state)) return [...closed, ...state];
  if (!isMap(closed) || !isMap(state)) return state;
  const out = { ...closed };
  for (const [k, v] of Object.entries(state)) out[k] = k in closed && key !== 'findings' && key !== 'cases' ? mergeClosed(closed[k], v, k) : v;
  return out;
}

/** Parses and validates state text; `closed` is the text of state-closed.yaml, when the feature has one. */
export function checkStateText(text, { closed, ...opts } = {}) {
  let parsed;
  try { parsed = parseYaml(text); }
  catch (e) { return { errors: [`YAML: ${e.message}`], warnings: [], schema: null }; }
  if (closed === undefined || !isMap(parsed)) return validateState(parsed, opts);
  const bad = (m) => ({ errors: [`state-closed.yaml: ${m}`], warnings: [], schema: null });
  let old;
  try { old = parseYaml(closed); } catch (e) { return bad(`YAML: ${e.message}`); }
  if (String(old.feature) !== String(parsed.feature)) return bad(`feature "${old.feature}" does not match state.yaml`);
  for (const k of Object.keys(old)) if (!['feature', 'subtasks', 'milestones'].includes(k)) return bad(`unexpected key ${k}`);
  for (const g of ['subtasks', 'milestones']) {
    for (const id of Object.keys(old[g] ?? {})) if (!isMap(parsed[g]?.[id])) return bad(`${g}.${id} is not in state.yaml`);
  }
  return validateState(mergeClosed(old, parsed), { ...opts, own: parsed });
}

/** Validates a state.yaml file together with the state-closed.yaml next to it. */
export function checkStateFile(file) {
  const dir = path.dirname(file); const closedFile = path.join(dir, 'state-closed.yaml');
  const closed = fs.existsSync(closedFile) ? fs.readFileSync(closedFile, 'utf8') : undefined;
  return checkStateText(fs.readFileSync(file, 'utf8'), { folder: path.basename(dir), closed });
}
