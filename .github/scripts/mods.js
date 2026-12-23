const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');

const LABELS = {
  name: 'Mod name',
  author: 'Author',
  version: 'Version',
  category: 'Category',
  summary: 'Summary',
  description: 'Description',
  readme: 'Read Me',
  homepage: 'GitHub repo',
  install: 'Install commands',
  uninstall: 'Uninstall commands',
  check: 'Installed check',
  cover: 'Cover image',
  gradient: 'Gradient colors',
  options: 'Options',
  agreement: 'Agreement',
};

const RISKS = [
  [/\bsudo\b/, 'uses sudo (administrator access)'],
  [/\brm\s+(-\w*[rf]\w*\s+)+/, 'deletes files with rm -r or rm -f'],
  [/(curl|wget)[^\n]*\|\s*(ba)?sh\b/, 'pipes a download straight into a shell'],
  [/\bbase64\b|\beval\b/, 'uses eval or base64, which can hide what runs'],
  [/releases\/latest\//, 'downloads "latest", which can change after review'],
  [/raw\.githubusercontent\.com\/[^/\s]+\/[^/\s]+\/(main|master)\//, 'downloads from a branch, which can change after review'],
  [/\.ssh|\.bashrc|\.profile|authorized_keys|systemctl/, 'touches login, SSH or background service settings'],
];

const text = (value) => (Array.isArray(value) ? value.join('\n') : typeof value === 'string' ? value : '');

function validate(mod) {
  const errors = [];
  if (!mod || typeof mod !== 'object') return ['The file must contain a JSON object.'];
  if (!/^[a-z0-9][a-z0-9._-]{0,63}$/.test(mod.id || '')) errors.push('"id" must use only a-z, 0-9, ".", "_" or "-".');
  for (const key of ['name', 'author', 'version', 'category', 'summary', 'description', 'homepage', 'cover', 'check', 'after', 'brokenNote']) {
    if (mod[key] !== undefined && typeof mod[key] !== 'string') errors.push(`"${key}" must be text.`);
  }
  if (mod.readme !== undefined && typeof mod.readme !== 'boolean') errors.push('"readme" must be true or false.');
  const broken = mod.brokenOn;
  if (broken !== undefined && !(Array.isArray(broken) && broken.every((v) => /^\d+(\.\d+)*$/.test(v)))) {
    errors.push('"brokenOn" must be a list of SteamOS versions such as ["3.8"].');
  }
  if (!text(mod.name).trim()) errors.push('A name is required.');
  if (!text(mod.install).trim()) errors.push('Install commands are required.');
  for (const key of ['install', 'uninstall']) {
    const value = mod[key];
    const ok = value === undefined || typeof value === 'string' || (Array.isArray(value) && value.every((line) => typeof line === 'string'));
    if (!ok) errors.push(`"${key}" must be text or a list of lines.`);
  }
  for (const key of ['homepage', 'cover']) {
    const value = text(mod[key]);
    const relative = key === 'cover' && /^[\w./-]+$/.test(value) && !value.includes('..');
    if (value && !/^https:\/\/\S+$/.test(value) && !relative) errors.push(`"${key}" must be an https link.`);
  }
  if (mod.gradient !== undefined) {
    const colors = mod.gradient;
    if (!Array.isArray(colors) || colors.length < 2 || !colors.every((c) => /^#[0-9a-fA-F]{6}$/.test(c))) {
      errors.push('A gradient needs two or more colors such as #0F9B8E.');
    }
  }
  return errors;
}

function warnings(mod) {
  const script = `${text(mod.install)}\n${text(mod.uninstall)}`;
  const found = RISKS.filter(([pattern]) => pattern.test(script)).map(([, message]) => message);
  if (!text(mod.uninstall).trim()) found.push('has no uninstall commands');
  return found;
}

function parseForm(body) {
  const source = `\n${(body || '').replace(/\r/g, '')}`;
  const marks = [];
  let from = 0;
  for (const [key, label] of Object.entries(LABELS)) {
    const heading = `\n### ${label}\n`;
    const at = source.indexOf(heading, from);
    if (at < 0) continue;
    marks.push({ key, at, start: at + heading.length });
    from = at + heading.length - 1;
  }
  const fields = {};
  marks.forEach((mark, i) => {
    let value = source.slice(mark.start, i + 1 < marks.length ? marks[i + 1].at : undefined).trim();
    if (value === '_No response_') value = '';
    if (mark.key === 'install' || mark.key === 'uninstall') value = value.replace(/^```\w*\n?/, '').replace(/\n?```$/, '').trim();
    fields[mark.key] = value;
  });
  return fields;
}

function toMod(fields, user) {
  const mod = {
    id: (fields.name || '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 64),
    name: fields.name || '',
    author: fields.author || user,
    version: fields.version || '1.0.0',
    category: fields.category || 'Other',
    summary: fields.summary || '',
  };
  if (fields.description) mod.description = fields.description;
  if (/- \[[xX]\]/.test(fields.readme || '')) mod.readme = true;
  if (fields.homepage) mod.homepage = fields.homepage;
  const cover = (fields.cover || '').match(/https:\/\/[^\s)"'<>]+/);
  if (cover) mod.cover = cover[0];
  else if (fields.cover) mod.cover = fields.cover;
  const colors = (fields.gradient || '').split(/[\s,]+/).filter(Boolean);
  if (colors.length) mod.gradient = colors;
  if (fields.check) mod.check = fields.check;
  mod.install = (fields.install || '').split('\n');
  if (fields.uninstall) mod.uninstall = fields.uninstall.split('\n');
  return mod;
}

function fence(content, language) {
  const longest = Math.max(2, ...(content.match(/`+/g) || []).map((run) => run.length));
  const ticks = '`'.repeat(longest + 1);
  return `${ticks}${language}\n${content}\n${ticks}`;
}

function prefixTitle(title) {
  const rest = (title || '').replace(/^\s*\[mod[^\]]*\]\s*/i, '').trim();
  return rest ? `[Mod] ${rest}` : '[Mod]';
}

function checkFolder(folder) {
  const seen = new Map();
  let failed = false;
  for (const file of fs.readdirSync(folder).filter((name) => name.endsWith('.json')).sort()) {
    let mod;
    let errors;
    try {
      mod = JSON.parse(fs.readFileSync(path.join(folder, file), 'utf8'));
      errors = validate(mod);
    } catch (error) {
      errors = [`Not valid JSON: ${error.message}`];
    }
    if (mod && seen.has(mod.id)) errors.push(`Same id as ${seen.get(mod.id)}.`);
    if (mod) seen.set(mod.id, file);
    errors.forEach((error) => console.log(`${file}: ERROR ${error}`));
    if (!errors.length) warnings(mod).forEach((warning) => console.log(`${file}: warning, ${warning}`));
    failed = failed || errors.length > 0;
  }
  console.log(failed ? 'Check failed.' : `Checked ${seen.size} mods.`);
  return !failed;
}

const run = (command, args) => execFileSync(command, args, { encoding: 'utf8' }).trim();

function submit() {
  const { issue, repository } = JSON.parse(fs.readFileSync(process.env.GITHUB_EVENT_PATH, 'utf8'));
  const number = String(issue.number);
  const comment = (body) => run('gh', ['issue', 'comment', number, '--body', body]);
  const branch = `mod/issue-${number}`;
  const title = prefixTitle(issue.title);
  if (title !== issue.title) run('gh', ['issue', 'edit', number, '--title', title]);

  const open = JSON.parse(run('gh', ['pr', 'list', '--head', branch, '--state', 'open', '--json', 'url']));
  if (open.length) {
    comment(`This submission is already waiting for review: ${open[0].url}\nTo change it, close that pull request and edit this issue again.`);
    return;
  }

  const fields = parseForm(issue.body);
  const mod = toMod(fields, issue.user.login);
  const errors = validate(mod);
  const file = `mods/${mod.id}.json`;
  const exists = !errors.length && fs.existsSync(file);
  const isUpdate = /- \[[xX]\] This updates/.test(fields.options || '');
  if (exists && !isUpdate) errors.push(`A mod with the id "${mod.id}" is already listed. Pick another name, or tick the update box.`);
  if (errors.length) {
    comment(`Thanks! Please fix these, then save your edit and the check will run again:\n\n${errors.map((e) => `- ${e}`).join('\n')}`);
    return;
  }

  const notes = warnings(mod);
  if (exists) notes.unshift('REPLACES a mod that is already listed. Confirm the submitter is its author.');
  const json = `${JSON.stringify(mod, null, 2)}\n`;
  const report = [
    `Submitted by ${issue.user.login} in #${number}.`,
    notes.length ? `**Check before merging:**\n${notes.map((n) => `- ${n}`).join('\n')}` : 'No common risk patterns found. Still read the commands.',
    'Open every script these commands download and read it too.',
    fence(json, 'json'),
  ].join('\n\n');

  run('git', ['config', 'user.name', 'github-actions[bot]']);
  run('git', ['config', 'user.email', '41898282+github-actions[bot]@users.noreply.github.com']);
  run('git', ['checkout', '-B', branch]);
  fs.mkdirSync('mods', { recursive: true });
  fs.writeFileSync(file, json);
  run('git', ['add', '--', file]);
  run('git', ['commit', '-m', `Add mod ${mod.id} (#${number})`]);
  run('git', ['push', '--force', 'origin', branch]);

  try {
    const url = run('gh', ['pr', 'create', '--head', branch, '--base', repository.default_branch,
      '--title', `Mod: ${mod.id}`, '--body', `${report}\n\nCloses #${number}`]);
    comment(`Passed the automatic check. A maintainer will review it here: ${url}`);
  } catch (error) {
    console.log(error.message);
    comment(`${report}\n\nThe pull request could not be opened automatically. Maintainer: ${repository.html_url}/compare/${branch}?expand=1`);
  }
}

if (require.main === module) {
  if (process.argv[2] === 'submit') submit();
  else process.exitCode = checkFolder(process.argv[3] || 'mods') ? 0 : 1;
}

module.exports = { prefixTitle, parseForm, toMod, validate, warnings };
