import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { browserSeed, fixtureResponse, createCaptureFixtures, ids, FIXED_TIME } from './fixtures.mjs';
import { captureBase, classifyCaptureRequest, createCaptureRouteHandler, createStaticReader, captureBounds,
  pngDimensions, captureScenarios, scenarios, VIEWPORT, MAX_IMAGE_BYTES } from './capture.mjs';

test('the room music capture points to the online screen and needs no external stream', async () => {
  const request = createCaptureFixtures('olc-musik');
  const settings = JSON.parse((await request('/api/olc/control')).body);
  const screens = JSON.parse((await request('/api/olc/control/screens')).body);
  assert.deepEqual(settings.extras.audio, { screenId: screens.find(s => s.online).id, enabled: true, volume: 20, streamUrl: null });
  assert.equal(JSON.parse((await createCaptureFixtures('olc-control')('/api/olc/control')).body).extras.audio, undefined);
});

test('the achievement ribbon only appears in its own capture', async () => {
  const path = '/api/achievements/recent';
  const recent = JSON.parse((await createCaptureFixtures('nyhedsbjaelke')(path)).body);
  assert.equal(recent.stories.length, 5);
  assert.ok(recent.stories.some(item => item.badgeId === null));
  assert.ok(recent.stories.every(item => Date.parse(recent.now) - Date.parse(item.awardedAtUtc) < 300000));
  assert.deepEqual(JSON.parse((await createCaptureFixtures('notifications')(path)).body).stories, []);
});

test('OLC simulates a missing cookie only for the temporary display scenario', async () => {
  const screen = createCaptureFixtures('olc-skaermadgang');
  const route = '/api/olc/dashboard';
  const code = JSON.stringify('demo');
  assert.equal((await screen(route)).status, 403);
  assert.equal((await screen(route, 'POST', code)).status, 204);
  assert.equal((await screen(route)).status, 403);
  const login = await screen(route + '?temporary=true', 'POST', code);
  assert.equal(JSON.parse(login.body).expiresAt, '2026-11-10T09:00:00.000Z');
  assert.equal((await screen(route)).status, 200);
  assert.equal((await createCaptureFixtures('olc-skaermadgang')(route)).status, 403);
});

test('OLC displays a complete fictional day without credentials or live connections', async () => {
  const scenario = scenarios.find(s => s.id === 'olc-dashboard');
  assert.equal(scenario.route, '/OLC/Dashboard');
  assert.equal(scenario.link.path, scenario.route);
  const fixture = createCaptureFixtures();
  const screen = JSON.parse((await fixture('/api/olc/dashboard')).body);
  assert.equal(screen.now, FIXED_TIME);
  for (const source of [screen.schedule, screen.kasper, screen.mathias, screen.deployments]) {
    assert.equal(source.updatedAt, screen.now);
    assert.equal(source.stale, false);
  }
  assert.equal(screen.schedule.data.classes.length, 4);
  for (const row of screen.schedule.data.classes) {
    assert.ok(row.current.start <= screen.now && screen.now < row.current.end);
    assert.ok(row.current.end <= row.next.start);
      assert.deepEqual(row.lessons.slice(0, 2), [row.current, row.next]);
  }
    assert.equal(screen.schedule.data.classes[0].lessons[3].attendanceMode, 'online');
  assert.deepEqual(screen.deployments.data.map(d => d.status), ['running', 'done', 'done']);
  assert.equal((await fixture('/api/olc/dashboard', 'POST')).status, 404);
  const control = scenarios.find(s => s.id === 'olc-control');
  assert.equal(control.route, '/OLC/Styring');
  const settings = JSON.parse((await fixture('/api/olc/control')).body);
  assert.equal(scenarios.find(s => s.id === 'olc-message').route, control.route);
  assert.equal(scenarios.find(s => s.id === 'olc-message-layout').route, control.route);
  const [emoji] = JSON.parse((await fixture('/api/olc/dashboard/message-emojis')).body);
  assert.ok(settings.message.includes(':' + emoji.name + ':') && settings.message.includes('👋'));
  assert.equal(emoji.contentUrl, JSON.parse((await fixture('/api/emojis')).body).find(e => e.id === emoji.id).contentUrl);
  assert.equal(settings.deploymentCount, screen.deployments.data.length);
  assert.equal(settings.showCommitMessages, true);
  assert.ok(settings.extras.showQr && settings.extras.showTimer && settings.extras.showTip && settings.extras.showNext);
  assert.equal(settings.extras.qrUrl, 'https://lup.dk/library');
  assert.ok(Date.parse(settings.extras.timerEnd) > Date.parse(screen.now));
  const board = JSON.parse((await fixture('/api/daily-quotes')).body);
  assert.equal(scenarios.find(s => s.id === 'dagens-citat').route, '/dagens-citat');
  assert.equal(scenarios.find(s => s.id === 'citatpulje').route, '/dagens-citat?vis=pulje');
  assert.ok(board.automatic && board.entries.some(e => e.id === board.automaticId && e.inPool && e.text === board.current.text));
  assert.ok(board.entries.some(e => e.inPool === false));
  assert.equal((await fixture('/api/daily-quotes/' + board.automaticId + '/pool', 'PUT')).status, 404);
  assert.equal(settings.extras.showQuote, true);
  assert.ok(board.entries.some(e => e.day == null) && board.canChoose);
  assert.deepEqual(Object.keys(board.current).sort(), ['day', 'source', 'text']);
  assert.deepEqual({ ...settings, quote: board.current }, JSON.parse((await fixture('/api/olc/dashboard/settings')).body));
  assert.equal((await fixture('/api/daily-quotes', 'POST')).status, 404);
  assert.equal((await fixture('/api/olc/control', 'PUT')).status, 404);
  const screens = JSON.parse((await fixture('/api/olc/control/screens')).body);
  assert.deepEqual(screens.map(s => s.online), [true, false]);
  assert.deepEqual(JSON.parse((await fixture('/api/olc/dashboard/heartbeat', 'POST')).body), screens[0]);
  assert.equal((await fixture('/api/olc/control/screens/' + screens[0].id, 'PUT')).status, 404);
});

test('project catalog has searchable projects, working covers and a repository-only guest view', () => {
  const scenario = scenarios.find(s => s.id === 'project-catalog');
  assert.equal(scenario.route, '/projects');
  assert.equal(scenario.link.path, scenario.route);
  assert.equal(scenario.ready, '.project-catalog .project-entry img.project-cover');
  const path = '/api/projects/catalog';
  const projects = JSON.parse(fixtureResponse(path).body);
  const guest = JSON.parse(fixtureResponse(`${path}?publicOnly=true`).body);
  assert.ok(projects.length > 12);
  assert.deepEqual(new Set(projects.map(p => p.kind)), new Set(['group', 'game', 'design']));
  assert.ok(projects.some(p => p.hasVideo && p.coverId && p.isPublic));
  assert.ok(projects.some(p => p.kind === 'game' && p.coverUrl));
  assert.ok(projects.some(p => p.kind === 'group' && p.path && !p.repositoryUrl));
  assert.equal(projects[0].repositoryUrl, JSON.parse(fixtureResponse(`/api/github-classroom/projects/${ids.group}`).body).url);
  for (const project of projects) {
    const cover = project.coverId
      ? JSON.parse(fixtureResponse(`/api/files/${project.coverId}/preview`).body).contentUrl : project.coverUrl;
    if (project.coverId || project.coverUrl) {
      assert.equal(classifyCaptureRequest({ url: new URL(cover, base).href }, base), 'static');
    }
  }
  assert.deepEqual(guest.map(p => p.repositoryUrl), projects.filter(p => p.isPublic).map(p => p.repositoryUrl));
  assert.equal(guest[0].subject, 'Programmering');
  assert.equal(guest.find(item => item.title === 'nordlys-station').subject, null);
  for (const item of guest) {
    assert.match(item.title, /^[a-z0-9-]+$/);
    assert.match(item.createdAtUtc, /T00:00:00\.000Z$/);
    assert.deepEqual(item, { kind: 'group', title: item.title, subject: item.subject,
      createdAtUtc: item.createdAtUtc, isPublic: true, repositoryUrl: `https://github.com/Mercantec-GHC/${item.title}` });
  }
  assert.equal(fixtureResponse(path, 'POST').status, 404);
});

test('the project banner capture uses a named group with no uploaded cover', () => {
  const scenario = scenarios.find(s => s.id === 'project-banner');
  const project = JSON.parse(fixtureResponse('/api/group-projects/' + scenario.route.split('/').at(-1)).body);
  assert.equal(project.groupName, 'Modige ugler');
  assert.equal(project.coverId, null);
  assert.deepEqual(JSON.parse(fixtureResponse('/api' + scenario.route + '/media').body).versions, []);
});

test('only the project name preview resumes a fictional hold draft at step four', async () => {
  const scenario = scenarios.find(s => s.id === 'hold-project-names');
  assert.equal(scenario.route, '/courses');
  const path = '/api/forloeb/guide';
  const preview = createCaptureFixtures(scenario.id);
  const { draft, managedGit, managedTemplates } = JSON.parse((await preview(path)).body);
  const { projects } = JSON.parse((await preview('/api/group-projects')).body);
  assert.equal(draft.step, 4);
  assert.equal(draft.subjectName, projects[0].subjects[0]);
  assert.ok(draft.allowEmpty && managedGit && managedTemplates[0].startsWith('Mercantec-GHC/'));
  assert.deepEqual(draft.pupils.map(p => p.group), projects.flatMap(p => p.members.map(() => p.groupName)));
  assert.equal(JSON.parse((await createCaptureFixtures('hold-setup')(path)).body).draft, null);
  assert.equal((await preview(path, 'POST')).status, 404);
});

test('project Git and rename preview share the fictional group, subject and public standard repo', () => {
  const project = JSON.parse(fixtureResponse(`/api/group-projects/${ids.group}`).body);
  const group = JSON.parse(fixtureResponse(`/api/groups?holdId=${ids.hold}`).body).find(g => g.id === project.id);
  const path = `/api/github-classroom/projects/${project.id}`;
  const git = JSON.parse(fixtureResponse(path).body);
  for (const id of ['project-git', 'project-repo-name']) {
    const scenario = scenarios.find(s => s.id === id);
    assert.equal(scenario.route, `/projects/group/${project.id}/git`);
    assert.equal(scenario.link.path, '/projects/mine');
  }
  assert.equal(project.groupName, group.name);
  assert.equal(project.groupVersion, group.version);
  assert.equal(git.fullName, `Mercantec-GHC/${project.subjects[0].toLowerCase()}-${group.name.toLowerCase().replaceAll(' ', '-')}-${project.id.slice(0, 8)}`);
  assert.equal(git.url, `https://github.com/${git.fullName}`);
  assert.equal(git.template, null);
  assert.equal(git.isPublic, true);
  assert.ok(project.canManage && git.canRenameRepository);
  assert.equal(fixtureResponse(`${path}/name`, 'PUT').status, 404);
});

test('personal quests display group progress with an individually claimable reward', async () => {
  const scenario = scenarios.find(s => s.id === 'project-quests');
  const get = createCaptureFixtures(scenario.id);
  const { quests, members } = JSON.parse((await get('/api/group-projects/' + ids.group)).body);
  assert.equal(scenario.pupil, true);
  assert.equal(scenario.route, '/afleveringer');
  assert.equal(scenario.selector, '.assignments');
  assert.equal(scenario.link.path, '/afleveringer');
  const before = JSON.parse((await get('/api/quest-rewards/me')).body);
  assert.equal(before.userSub, ids.student);
  assert.equal(before.pending[0].questId, quests[1].id);
  const claim = '/api/quest-rewards/' + quests[1].id + '/claim';
  const after = JSON.parse((await get(claim, 'POST')).body);
  assert.equal(after.overview.gold, before.gold + before.pending[0].gold);
  assert.equal(after.overview.xp, before.xp + before.pending[0].xp);
  assert.equal(JSON.parse((await get(claim, 'POST')).body).claimed, false);
  assert.deepEqual(quests.map(q => q.projectRequirement), ['description', 'image', 'readme', 'video']);
  assert.deepEqual(quests.map(q => q.projectMinWords), [30, null, 100, null]);
  assert.equal(quests.filter(q => q.completed).length, 2);
  assert.equal(quests[1].approvedMembers.length, members.length);
});

test('deployment dashboard shows a recent successful group release and earlier attempts across projects', async () => {
  const scenario = scenarios.find(s => s.id === 'project-deployments');
  const get = createCaptureFixtures(scenario.id);
  assert.equal(scenario.route, '/projects/deployments');
  assert.equal(scenario.link.path, scenario.route);
  assert.equal(scenario.selector, '.deployment-stage');
  const { projects, fetchedAt } = JSON.parse((await get('/api/projects/deployments')).body);
  const activity = projects.flatMap(project => project.repositories.flatMap(repo => repo.services.flatMap(service =>
    service.recent.map(event => ({ project, service, event }))))).sort((a, b) => b.event.createdAt.localeCompare(a.event.createdAt));
  assert.deepEqual(activity.map(a => a.event.status), ['done', 'running', 'error', 'done', 'cancelled', 'done']);
  const { project, service, event } = activity[0];
  assert.deepEqual([project.title, project.holdName, project.groupName], ['Klimastation', 'H3', 'Raske ræve']);
  assert.equal(service.name, 'Dashboard');
  assert.equal(service.addresses[0].url, 'https://klima.example.org');
  assert.equal(service.addresses[0].state, 'online');
  assert.deepEqual(service.latest, event);
  assert.deepEqual(service.lastSuccess, event);
  assert.equal(Date.parse(FIXED_TIME) - Date.parse(event.finishedAt), 60_000);
  assert.ok(event.finishedAt <= fetchedAt);
  assert.equal(activity[1].event.finishedAt, null);
  assert.equal(activity[3].service.addresses[0].state, 'offline');
  const history = await get('/api/projects/deployments/services/' + service.key + '/history');
  assert.deepEqual(JSON.parse(history.body), [event, activity[4].event]);
});

test('a failed deployment and an online endpoint stay distinct on the project page', async () => {
  const get = createCaptureFixtures('project-deployments');
  const { projects } = JSON.parse((await get('/api/projects/deployments')).body);
  const api = projects[0].repositories[0].services.find(s => s.latest.status === 'error');
  assert.equal(api.addresses[0].state, 'online');
  assert.ok(projects.some(p => !p.projectId));
  assert.ok(projects.some(p => p.repositories.length === 0));
  assert.deepEqual(JSON.parse((await get('/api/projects/deployments/services/' + api.key + '/history')).body), [api.latest]);
});

test('project logbook has an editable personal day and a separate read-only classmate entry', async () => {
  const scenario = scenarios.find(s => s.id === 'project-logbook');
  const get = createCaptureFixtures(scenario.id);
  const path = '/api/group-projects/' + ids.group + '/logbook';
  const mine = JSON.parse((await get(path)).body);
  assert.equal(scenario.route, '/projects/group/' + ids.group + '/notes');
  assert.equal(mine.canWrite, true);
  assert.ok(mine.completedDays.includes(mine.today));
  const other = JSON.parse((await get(path + '?memberId=' + mine.members.find(m => !m.isMe).id)).body);
  assert.equal(other.canWrite, false);
  assert.notEqual(other.text, mine.text);
  assert.equal(other.feedback.length, 0);
  assert.equal(mine.feedback.length, 1);
  const teacher = JSON.parse((await createCaptureFixtures('project-log-feedback')(path)).body);
  assert.equal(teacher.canWrite, false);
  assert.equal(teacher.canGiveFeedback, true);
  assert.equal(teacher.feedback[0].teacherName, 'Sofie Dahl');
});

test('a managing teacher can add video and preview a project image without submission rights or external calls', async () => {
  const scenario = scenarios.find(s => s.id === 'project-image-ai');
  const get = createCaptureFixtures(scenario.id);
  const project = JSON.parse((await get('/api/group-projects/' + ids.group)).body);
  assert.equal(project.coverId, null);
  assert.equal(project.canManage, true);
  assert.equal(project.canEdit, false);
  const permissions = JSON.parse((await get('/api/projects/group/' + ids.group + '/media')).body);
  assert.equal(permissions.canUploadImage, true);
  assert.equal(permissions.canUploadVideo, true);
  assert.equal(permissions.canUpload, false);
  assert.ok(project.description.length > 0);
  const preview = await get('/api/projects/group/' + ids.group + '/cover-preview', 'POST');
  assert.equal(preview.headers['X-LUP-Project-GitHub'], 'readme');
  assert.ok(preview.staticPath.startsWith('/images/'));
});

test('group creation previews nested project files from the chosen template', async () => {
  const scenario = scenarios.find(s => s.id === 'group-git-template');
  assert.equal(scenario.selector, '.hold-group-form.with-repository');
  const get = createCaptureFixtures(scenario.id);
  const endpoint = `/api/github-classroom/holds/${ids.hold}/group-repositories`;
  const offer = JSON.parse((await get(endpoint)).body);
  const template = offer.templates[0].fullName;
  assert.equal(offer.allowEmpty, true);
  const params = new URLSearchParams({ template, version: offer.version });
  const tree = JSON.parse((await get(`${endpoint}/preview?${params}`)).body);
  assert.equal(tree.fullName, template);
  assert.ok(tree.paths.includes('sensor/src/main.cpp'));
  assert.ok(tree.paths.includes('README.md'));
  assert.equal((await get(`${endpoint}/preview?template=other&version=3`)).status, 404);
});

test('project Git preview lists a navigable C# project on the README branch', () => {
  const scenario = scenarios.find(s => s.id === 'project-git');
  assert.equal(scenario.selector, '.project-git');
  const repo = `/api/github-classroom/projects/${ids.group}`;
  const readme = JSON.parse(fixtureResponse(`${repo}/readme`).body);
  const root = JSON.parse(fixtureResponse(`${repo}/files`).body);
  assert.equal(root.branch, readme.branch);
  assert.equal(root.path, '');
  assert.equal(root.truncated, false);
  assert.equal(root.entries.find(e => e.name === 'README.md').size, Buffer.byteLength(readme.text));
  assert.ok(root.entries.some(e => e.type === 'file' && e.name === 'Klima.slnx'));
  assert.ok(root.entries.some(e => e.type === 'dir' && e.name === 'src'));
  const src = JSON.parse(fixtureResponse(`${repo}/files?path=src`).body);
  assert.ok(src.entries.some(e => e.type === 'dir' && e.name === 'Models'));
  const program = JSON.parse(fixtureResponse(`${repo}/file?path=src%2FProgram.cs`).body);
  assert.equal(program.path, 'src/Program.cs');
  assert.equal(program.branch, root.branch);
  assert.match(program.text, /app\.MapGet/);
  assert.equal(src.entries.find(e => e.name === 'Program.cs').size, Buffer.byteLength(program.text));
  const models = JSON.parse(fixtureResponse(`${repo}/files?path=src%2FModels`).body);
  assert.equal(models.path, 'src/Models');
  assert.ok(models.entries.some(e => e.name.endsWith('.cs') && e.size > 0));
  assert.equal(fixtureResponse(`${repo}/files?path=missing`).status, 404);
  assert.equal(fixtureResponse(`${repo}/file?path=src`).status, 404);
  assert.equal(fixtureResponse(`${repo}/file?path=src%2FProgram.cs`, 'PUT').status, 404);
  assert.equal(fixtureResponse(`${repo}/files`, 'POST').status, 404);
});

test('project notebook shows the same group members and an independent shared home', () => {
  const scenario = scenarios.find(s => s.id === 'project-notebook');
  const project = JSON.parse(fixtureResponse(`/api/group-projects/${ids.group}`).body);
  const book = JSON.parse(fixtureResponse(`/api/notebooks/projects/${ids.group}`).body);
  assert.equal(scenario.route, `/projects/group/${project.id}/notes`);
  assert.equal(scenario.link.path, '/projects/mine');
  assert.equal(book.projectId, project.id);
  assert.equal(book.holdId, project.holdId);
  assert.notEqual(book.notebookId, ids.notebook);
  assert.equal(book.pages.filter(p => !p.membershipId).length, 1);
  const home = JSON.parse(fixtureResponse(`/api/notebooks/pages/${book.pages[0].id}/context`).body);
  assert.equal(home.projectId, project.id);
  assert.equal(home.canEdit, true);
  assert.equal(home.canComment, true);
  assert.deepEqual(book.pages.filter(p => p.membershipId).map(p => p.title), project.members);
});

test('hold setup and group overview use synthetic, consistent data', () => {
  const [hold] = JSON.parse(fixtureResponse('/api/holds/mine?includeArchived=true').body);
  const guide = JSON.parse(fixtureResponse('/api/forloeb/guide').body);
  const board = JSON.parse(fixtureResponse(`/api/group-projects?holdId=${hold.holdId}`).body);
  assert.equal(guide.draft, null);
  assert.equal(guide.managedGit, true);
  assert.equal(board.projects.flatMap(p => p.members).length, hold.memberCount);
  assert.ok(board.projects.every(p => p.holdId === hold.holdId && p.pageCount === p.members.length + 1));
  assert.ok(board.projects.some(p => p.quests.some(q => q.approvedMembers.length === p.members.length)));
  assert.ok(board.projects.some(p => p.gitStatus === 'choice' && !p.readmeStatus));
  assert.equal(scenarios.find(s => s.id === 'hold-projects').route, `/courses/${hold.forloebId}?view=projects`);
});

const base = 'http://web:3000/';
function requestRoute(url, method = 'GET', navigation = false, body = null) {
  const seen = {};
  return { seen, request: () => ({ url: () => url, method: () => method, postData: () => body, isNavigationRequest: () => navigation,
    headers: () => ({ authorization: 'Bearer must-not-forward', cookie: 'must-not-forward', 'x-service-key': 'must-not-forward' }) }),
  fulfill: async response => { seen.fulfilled = response; }, abort: async reason => { seen.aborted = reason; } };
}

test('only the configured web origin and registered routes/public static prefixes can reach a web fetch', () => {
  assert.equal(classifyCaptureRequest({ url: 'http://web:3000/_framework/dotnet.native.wasm' }, base), 'static');
  assert.equal(classifyCaptureRequest({ url: 'http://web:3000/js/notion-graph.js?v=connections-20261108' }, base), 'static');
  // EditorAssets combines the JS and CSS SHA256 hashes into one 129-character cache version.
  assert.equal(classifyCaptureRequest({ url: `http://web:3000/notion-editor/editor.js?v=${'A'.repeat(64)}-${'B'.repeat(64)}` }, base), 'static');
  assert.equal(classifyCaptureRequest({ url: 'http://web:3000/profile', navigation: true }, base), 'static');
  for (const url of ['https://mercantec.tech/api/users', 'http://other:3000/images/avatar.png', 'http://web:3000/admin',
    'http://web:3000/images/%2f..%2fapi/users', 'http://web:3000/images/x.png?access_token=sensitive',
    'http://web:3000/service-worker.js', 'http://web:3000/unknown-route']) {
    assert.equal(classifyCaptureRequest({ url }, base), 'blocked', url);
  }
  assert.equal(classifyCaptureRequest({ url: 'http://web:3000/profile', method: 'POST', navigation: true }, base), 'blocked');
  for (const value of ['file:///etc/passwd', 'http://user:password@web:3000/', 'http://web:3000/api/', 'http://web:3000/?key=value'])
    assert.throws(() => captureBase(value));
});

test('API reads and mutations are local fixtures; unknown endpoints never call the web API', async () => {
  const fetched = [];
  const handler = createCaptureRouteHandler({ baseUrl: base, readStatic: async url => { fetched.push(url); throw new Error('not expected'); } });
  for (const [path, method] of [['api/me/avatars', 'GET'], ['api/notebooks/mine', 'POST'], ['api/references/graph', 'POST'],
    ['api/private-user-data', 'GET'], ['api/private-user-data', 'DELETE']]) {
    const route = requestRoute(new URL(path, base).href, method);
    await handler(route);
    assert.ok(route.seen.fulfilled, `${method} ${path}`);
    assert.equal(route.seen.aborted, undefined);
  }
  assert.deepEqual(fetched, []);
  assert.equal(fixtureResponse('/api/private-user-data', 'GET').status, 404);
  assert.equal(fixtureResponse('/api/private-user-data', 'POST').status, 404);
});

test('static transport never forwards browser credentials or follows a redirect', async () => {
  const calls = [];
  const readStatic = createStaticReader(base, async (url, init) => { calls.push({ url, init });
    return new Response('export const rendered=true;', { headers: { 'content-type': 'text/javascript' } }); });
  const handler = createCaptureRouteHandler({ baseUrl: base, readStatic });
  const route = requestRoute('http://web:3000/js/lup-ui.js');
  await handler(route);
  assert.equal(calls.length, 1);
  assert.equal(calls[0].init.method, 'GET');
  assert.equal(calls[0].init.credentials, 'omit');
  assert.equal(calls[0].init.redirect, 'error');
  assert.deepEqual(Object.keys(calls[0].init.headers).sort(), ['accept', 'accept-encoding']);
  assert.equal(JSON.stringify(calls).includes('must-not-forward'), false);
  assert.equal(route.seen.fulfilled.contentType, 'text/javascript');
  await assert.rejects(readStatic('http://web:3000/api/users'));
});

test('external requests and authentication endpoints are aborted without even reading a fixture', async () => {
  let fixtureCalls = 0, staticCalls = 0;
  const handler = createCaptureRouteHandler({ baseUrl: base, fixtures: () => { fixtureCalls++; }, readStatic: () => { staticCalls++; } });
  for (const url of ['https://auth.example/oauth/authorize', 'https://mercantec.tech/api/me', 'http://web:3000/auth/callback?code=private']) {
    const route = requestRoute(url, 'GET', true);
    await handler(route);
    assert.equal(route.seen.aborted, 'blockedbyclient');
    assert.equal(route.seen.fulfilled, undefined);
  }
  assert.equal(fixtureCalls, 0); assert.equal(staticCalls, 0);
});

test('even fixture image indirection must name a recognized public static resource', async () => {
  const calls = [];
  const handler = createCaptureRouteHandler({ baseUrl: base, fixtures: () => ({ status: 200, staticPath: '/api/users', contentType: 'image/webp' }),
    readStatic: async url => { calls.push(url); return { body: Buffer.alloc(1) }; } });
  const route = requestRoute('http://web:3000/api/platform-updates/images/example');
  await handler(route);
  assert.equal(route.seen.aborted, 'blockedbyclient');
  assert.deepEqual(calls, []);
});

test('rejected static reads never place their URL, headers or error in a browser response', async () => {
  const handler = createCaptureRouteHandler({ baseUrl: base, readStatic: async () => {
    throw new Error('sensitive-host-details and worker-service-key must stay private');
  } });
  const route = requestRoute('http://web:3000/notion-editor/editor.js');
  await handler(route);
  assert.deepEqual(route.seen, { aborted: 'failed' });
  const settings = requestRoute('http://web:3000/appsettings.Production.json');
  await handler(settings);
  const data = JSON.parse(settings.seen.fulfilled.body);
  assert.equal(data.ApiBaseUrl, `${base}api/`);
  assert.equal(data.Auth.Authority, 'https://invalid.example');
  assert.equal(JSON.stringify(data).includes('ServiceKey'), false);
});

test('Lectio profile capture uses a pupil without a match or teacher links', async () => {
  const scenario = scenarios.find(s => s.id === 'lectio-elevprofil');
  assert.equal(scenario.route, '/lectio');
  const seed = browserSeed(scenario);
  const claims = JSON.parse(Buffer.from(seed.token.split('.')[1], 'base64url'));
  assert.equal(claims.sub, ids.student);
  assert.equal(claims.role, 'Student');
  const fixture = createCaptureFixtures(scenario.id);
  const me = await fixture('/api/lectio/me');
  assert.equal(me.headers, undefined);
  assert.deepEqual(JSON.parse(me.body), { lectio: null });
  assert.deepEqual(JSON.parse((await fixture('/api/lectio/me/lectio-candidates')).body),
    { authName: claims.name, candidates: [] });
  const teacher = await createCaptureFixtures('lectio')('/api/lectio/me');
  assert.equal(teacher.headers['X-LUP-Lectio-Site'], 'https://teacher.example.test');
});

test('student dashboard aligns pupil, classes, ongoing activity and open assignments with the capture clock', async () => {
  const scenario = scenarios.find(s => s.id === 'elevoverblik');
  assert.equal(scenario.route, '/student');
  assert.equal(scenario.ready, '.student-home[data-ready=true] .student-hold-row');
  assert.equal(scenario.link.path, '/lectio');
  const claims = JSON.parse(Buffer.from(browserSeed(scenario).token.split('.')[1], 'base64url'));
  assert.equal(claims.role, 'Student');
  const get = createCaptureFixtures(scenario.id);
  const read = async path => JSON.parse((await get('/api/' + path)).body);
  assert.equal((await read('me')).sub, claims.sub);
  assert.equal((await read('me/profile')).displayName, claims.name);
  const holds = await read('holds/mine');
  const plan = await read('calendar/holds?from=2026-11-09&to=2026-11-16');
  assert.equal(holds.length, 2);
  assert.ok(holds.every(h => !h.canManage && !h.archived));
  assert.deepEqual(plan.holds.map(h => h.holdId), holds.map(h => h.holdId));
  assert.ok(plan.events.some(e => e.startUtc <= FIXED_TIME && e.endUtc > FIXED_TIME));
  assert.ok(plan.events.some(e => e.startUtc > FIXED_TIME));
  const { items } = await read('me/actions?version=2');
  assert.deepEqual(items.map(i => i.state), ['changes-requested', 'missing']);
  for (const item of items) {
    assert.equal(item.kind, 'submission');
    assert.ok(holds.some(h => h.forloebId === item.workspaceId && h.holdId === item.holdId));
    assert.ok(plan.deadlines.some(d => d.questId === item.resourceId && d.deadlineUtc === item.deadlineUtc && d.deadlineUtc > FIXED_TIME));
  }
  const { lectioId } = (await read('lectio/me')).lectio;
  assert.equal((await read('lectio/me/student')).lectioId, lectioId);
  assert.ok((await read('lectio/students/' + lectioId + '/studieplan')).schoolPeriods.some(p => p.startDate <= FIXED_TIME && p.endDate > FIXED_TIME));

  const preview = createCaptureFixtures('student-preview');
  assert.equal(JSON.parse((await preview('/api/me')).body).sub, ids.teacher);
  assert.deepEqual(JSON.parse((await preview('/api/holds/mine?asUser=' + claims.sub)).body), holds);
  assert.equal(JSON.parse((await preview('/api/holds/mine')).body)[0].canManage, true);
  const later = new Date('2027-03-16T08:30:00Z');
  const other = createCaptureFixtures(scenario.id, later);
  assert.ok(JSON.parse((await other('/api/calendar/holds')).body).events.some(e =>
    Date.parse(e.startUtc) <= later && Date.parse(e.endUtc) > later));
});

test('browser state contains only the fixed fake identity and never a worker service key', () => {
  const before = process.env.RELEASE_NEWS_SERVICE_KEY;
  process.env.RELEASE_NEWS_SERVICE_KEY = 'canary-worker-service-key-not-for-browser';
  try {
    const seed = browserSeed();
    const claims = JSON.parse(Buffer.from(seed.token.split('.')[1], 'base64url').toString());
    assert.equal(claims.sub, ids.teacher); assert.equal(claims.role, 'Teacher');
    assert.equal(claims.email, 'underviser@example.test');
    assert.equal(seed.fixedTime, FIXED_TIME);
    assert.equal(JSON.stringify(seed).includes(process.env.RELEASE_NEWS_SERVICE_KEY), false);
    assert.deepEqual(seed, browserSeed());
    assert.equal(browserSeed({ guest: true }).token, null);
    assert.equal(browserSeed({ theme: 'arcade' }).theme, 'arcade');
    assert.equal(browserSeed({ theme: 'unknown' }).theme, 'light');
  } finally {
    if (before === undefined) delete process.env.RELEASE_NEWS_SERVICE_KEY; else process.env.RELEASE_NEWS_SERVICE_KEY = before;
  }
});

test('focused clips stay inside the DPR-one viewport and never exceed 1100 pixels high', () => {
  assert.deepEqual(captureBounds({ x: -30, y: -20, width: 1600, height: 9000 }), { x: 0, y: 0, width: 1440, height: 1100 });
  assert.deepEqual(captureBounds({ x: 120.4, y: 40.8, width: 700.2, height: 3000 }, VIEWPORT, 600), { x: 120, y: 40, width: 701, height: 600 });
  assert.throws(() => captureBounds({ x: 1450, y: 10, width: 500, height: 100 }));
  assert.throws(() => captureBounds({ x: 10, y: 10, width: 0, height: 0 }));
  assert.equal(MAX_IMAGE_BYTES, 2 * 1024 * 1024);
});

test('PNG validation rejects broken images and oversized or empty raster dimensions', () => {
  const png = Buffer.alloc(33); Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]).copy(png);
  png.write('IHDR', 12); png.writeUInt32BE(800, 16); png.writeUInt32BE(600, 20);
  assert.deepEqual(pngDimensions(png), { width: 800, height: 600 });
  png.writeUInt32BE(3000, 20); assert.throws(() => pngDimensions(png));
  assert.throws(() => pngDimensions(Buffer.from('not a screenshot')));
});

test('unknown scenario IDs never launch a browser, leak an error, write a file or supply an unrelated image', async () => {
  const result = await captureScenarios({ baseUrl: 'http://invalid.example/', outputDir: '/not-used',
    scenarioIds: ['not-registered', '../private', '__proto__'] });
  assert.equal(Object.getPrototypeOf(result), null);
  for (const value of Object.values(result)) assert.deepEqual(value, { ok: false, reason: 'unsupported_scenario' });
  assert.equal(Object.values(result).some(value => value.path), false);
});

test('browser launch failures return safe codes for every selected scenario without leaking raw diagnostics', async () => {
  const temporaryRoot = path.resolve(tmpdir());
  const directory = await mkdtemp(path.join(temporaryRoot, 'lup-capture-launch-'));
  const previous = process.env.PLAYWRIGHT_MODULE;
  const secret = 'canary-service-key-that-must-never-leak';
  try {
    const cases = [
      [`browserType.launch: EACCES read-only file system /private/home/${secret}`, 'browser_cache_not_writable'],
      [`browserType.launch: chrome_crashpad_handler: --database is required ${secret}`, 'browser_cache_not_writable'],
      [`browserType.launch: executable missing /private/browser/${secret}`, 'browser_launch_failed']
    ];
    for (const [index, [message, reason]] of cases.entries()) {
      const moduleFile = path.join(directory, `launcher-${index}.mjs`);
      await writeFile(moduleFile, `export const chromium={launch:async()=>{throw new Error(${JSON.stringify(message)});}};`);
      process.env.PLAYWRIGHT_MODULE = moduleFile;
      const outputDir = path.join(directory, `images-${index}`);
      const result = await captureScenarios({ baseUrl: base, outputDir, scenarioIds: ['library', 'editor', 'unknown'] });
      assert.deepEqual(result.library, { ok: false, reason });
      assert.deepEqual(result.editor, { ok: false, reason });
      assert.deepEqual(result.unknown, { ok: false, reason: 'unsupported_scenario' });
      const serialized = JSON.stringify(result);
      for (const raw of [secret, message, '/private/', 'browserType.launch', 'stack']) assert.equal(serialized.includes(raw), false);
      assert.deepEqual(await readdir(outputDir), []);
    }
  } finally {
    if (previous === undefined) delete process.env.PLAYWRIGHT_MODULE; else process.env.PLAYWRIGHT_MODULE = previous;
    assert.equal(path.dirname(path.resolve(directory)), temporaryRoot);
    assert.ok(path.basename(directory).startsWith('lup-capture-launch-'));
    await rm(directory, { recursive: true, force: true });
  }
});

test('slides gallery mirrors the published catalogue but only serves covers', async () => {
  assert.equal(scenarios.find(scenario => scenario.id === 'slides').route, '/slides');
  const decks = JSON.parse(fixtureResponse('/api/slides').body);
  assert.deepEqual(decks, JSON.parse(await readFile(new URL('../api/Slides/catalog.json', import.meta.url), 'utf8')));
  for (const deck of decks) {
    const path = '/api/slides/' + deck.slug;
    const cover = fixtureResponse(path + '/files/' + deck.cover);
    assert.equal(cover.body.toString('ascii', 8, 12), 'WEBP');
    assert.equal(fixtureResponse(path + '/document').status, 404);
    for (const slide of deck.slides.filter(slide => slide.thumbnail !== deck.cover))
      assert.equal(fixtureResponse(path + '/files/' + slide.thumbnail).status, 404);
  }
});

test('teacher tools preview the character tour without opening it on other visits or saving a dismissal', () => {
  const scenario = scenarios.find(s => s.id === 'velkommen-til-lup');
  assert.equal(scenario.route, '/teacher/tools');
  assert.equal(scenario.link.path, scenario.route);
  assert.equal(scenario.selector, 'dialog.home-onboarding[open]');
  const path = '/api/me/onboarding';
  const steps = JSON.parse(fixtureResponse(path + '?preview=teacher').body);
  assert.deepEqual(steps.map(step => step.stop), ['welcome', 'courses', 'notes', 'notifications', 'tools']);
  assert.match(steps[0].text, /LUPP/);
  assert.deepEqual(JSON.parse(fixtureResponse(path).body), []);
  assert.equal(fixtureResponse(path, 'PUT').status, 404);
});

test('pupil survey capture opens an isolated eight-step survey without login or submission', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-elev');
  assert.equal(scenario.route, '/eval/DEMO42');
  assert.equal(scenario.link.path, '/eval');
  assert.equal(scenario.guest, true);
  assert.equal(browserSeed(scenario).token, null);
  assert.equal(scenario.selector, '.survey');
  assert.equal(scenario.ready, '.survey .rating-face');
  const request = createCaptureFixtures(scenario.id);
  const path = '/api' + scenario.route;
  const survey = JSON.parse((await request(path)).body);
  assert.equal(survey.open, true);
  assert.equal(survey.code, 'DEMO42');
  assert.equal(survey.sections.length, 2);
  const questions = survey.sections.flatMap(section => section.questions);
  assert.deepEqual(questions, survey.questions);
  assert.equal(questions.reduce((count, item) => count + (item.matrixItems.length || 1), 0), 8);
  assert.equal(questions[0].matrixItems[0], 'Jeg får hjælp, når jeg har brug for det.');
  assert.deepEqual(questions[0].scaleLabels, ['Meget uenig', 'Uenig', 'Hverken eller', 'Enig', 'Meget enig']);
  assert.equal((await request(path + '/responses', 'POST', '{}')).status, 404);
  assert.equal((await request('/api/eval/OTHER')).status, 404);
  assert.equal((await createCaptureFixtures('eval-underviser')(path)).status, 404);
});

test('teacher results capture matches the fictional anonymous replies and only serves read requests', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-resultater');
  assert.equal(scenario.route, '/teacher/eval/evaluations/demo42/results');
  assert.equal(scenario.link.path, '/teacher/eval');
  assert.ok(browserSeed(scenario).token);
  assert.equal(scenario.selector, '.results-page');
  assert.equal(scenario.ready, '.result-overview');
  const request = createCaptureFixtures(scenario.id);
  const path = '/api/teacher/eval/evaluations/demo42';
  const evaluation = JSON.parse((await request(path)).body);
  const summary = JSON.parse((await request(path + '/results/summary')).body);
  const replies = JSON.parse((await request(path + '/results/responses')).body);
  assert.equal(summary.evaluationId, evaluation.id);
  assert.equal(summary.totalResponses, 20);
  assert.equal(replies.length, summary.totalResponses);
  assert.equal(new Set(replies.map(r => r.id)).size, replies.length);
  const times = replies.map(r => r.submittedAt);
  assert.deepEqual(times, [...times].sort().reverse());
  assert.deepEqual([2, 3, 4, 5, 6].map(day => times.filter(t => t.startsWith('2026-11-0' + day)).length), [2, 4, 8, 5, 1]);
  const [scale, pace, methods, project, practice, suggestion] = summary.questions;
  assert.equal(scale.answerCount, 100);
  assert.equal(scale.average, 3.76);
  assert.deepEqual(scale.rows.map(row => row.average), [4.45, 4.1, 3.85, 3.5, 2.9]);
  assert.deepEqual([1, 2, 3, 4, 5].map(value =>
    scale.rows.reduce((sum, row) => sum + row.distribution[value], 0)), [5, 11, 18, 35, 31]);
  assert.deepEqual(pace.options.map(o => o.count), [3, 14, 3]);
  assert.deepEqual(methods.options.map(o => o.count), [15, 11, 8, 6]);
  assert.equal(methods.selectionCount, 40);
  assert.equal(methods.answerCount, 20);
  assert.deepEqual(project.options.map(o => o.count), [16, 4]);
  assert.deepEqual([practice.texts.length, suggestion.texts.length], [8, 6]);
  assert.equal((await request(path, 'DELETE')).status, 404);
  assert.equal((await createCaptureFixtures('eval-elev')(path + '/results/responses')).status, 404);
});

test('shared template capture includes different survey lengths and a conditional group section', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-skabeloner');
  assert.equal(scenario.route, '/teacher/eval/templates');
  assert.equal(scenario.link.path, scenario.route);
  assert.equal(scenario.selector, '.eval-teacher .overview');
  assert.equal(scenario.ready, '.template-record .template-use');
  assert.ok(browserSeed(scenario).token);
  const path = '/api' + scenario.route;
  const templates = JSON.parse(fixtureResponse(path).body);
  assert.deepEqual(JSON.parse((await createCaptureFixtures(scenario.id)(path)).body), templates);
  assert.deepEqual(templates.map(({ name, structure }) =>
    [name, structure.length, structure.flatMap(s => s.questions).length]), [
    ['Afslutning på projektforløb', 3, 8],
    ['Kort feedback på dagens lektion', 1, 2],
    ['Midtvejsevaluering', 2, 6],
  ]);
  const [project, group] = templates[0].structure;
  const source = project.questions.find(q => q.stableKey === group.showWhen.sourceKey);
  assert.equal(source.type, 'YES_NO');
  assert.equal(group.showWhen.op, 'choiceEquals');
  assert.deepEqual(group.showWhen.choiceIndexes.map(i => source.choiceOptions[i]), ['Ja']);
  const scale = project.questions.find(q => q.type === 'SCALE');
  assert.equal(scale.matrixItems.length, 3);
  assert.equal(scale.scaleLabels.length, scale.scaleMax - scale.scaleMin + 1);
  assert.equal(fixtureResponse(path, 'POST').status, 404);
});

test('evaluation editor opens a draft from the shared project template and keeps its branch intact', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-editor');
  assert.equal(scenario.route, '/teacher/eval/evaluations/byg42');
  assert.equal(scenario.link.path, '/teacher/eval');
  assert.equal(scenario.selector, '.eval-teacher .editor-space');
  assert.equal(scenario.ready, '.builder-question');
  assert.ok(browserSeed(scenario).token);
  const path = '/api' + scenario.route;
  const request = createCaptureFixtures(scenario.id);
  const draft = JSON.parse((await request(path)).body);
  const templates = '/api/teacher/eval/templates';
  const project = JSON.parse(fixtureResponse(templates + '/afslutning').body);
  assert.deepEqual(project, JSON.parse(fixtureResponse(templates).body).find(t => t.id === 'afslutning'));
  assert.equal(draft.title, project.name);
  assert.equal(draft.status, 'DRAFT');
  assert.deepEqual(draft._count, { questions: 8, responses: 0 });
  assert.deepEqual(draft.questions, draft.sections.flatMap(s => s.questions));
  assert.equal(new Set(draft.questions.map(q => q.id)).size, 8);
  assert.ok(draft.sections.every(s => s.questions.every(q => q.sectionId === s.id)));
  const branch = draft.sections[1].showWhen;
  assert.deepEqual(branch, project.structure[1].showWhen);
  assert.ok(draft.sections[0].questions.some(q => q.stableKey === branch.sourceKey));
  assert.equal((await request(path + '/structure', 'PUT')).status, 404);
  assert.equal(fixtureResponse(templates + '/afslutning', 'PATCH').status, 404);
});

test('branching graph starts on an isolated template with a matrix source and no existing rules', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-forgreninger');
  assert.equal(scenario.route, '/teacher/eval/templates/sti42');
  assert.equal(scenario.link.path, '/teacher/eval/templates');
  assert.equal(scenario.selector, '.branch-editor');
  assert.equal(scenario.ready, '.builder-question');
  assert.ok(browserSeed(scenario).token);
  const path = '/api' + scenario.route;
  const request = createCaptureFixtures(scenario.id);
  const { id, structure } = JSON.parse((await request(path)).body);
  assert.equal(id, 'sti42');
  assert.deepEqual(structure.map(s => s.questions.length), [3, 2, 2, 4]);
  const questions = structure.flatMap(s => s.questions);
  assert.ok([...structure, ...questions].every(item => !item.showWhen));
  assert.equal(new Set(questions.map(q => q.stableKey)).size, 11);
  assert.equal(questions[0].type, 'SCALE');
  assert.ok(questions[0].matrixItems.length > 1);
  assert.ok(questions.some(q => q.text.length > 100));
  assert.equal((await request(path, 'PATCH')).status, 404);
  assert.equal((await createCaptureFixtures('eval-editor')(path)).status, 404);
});

test('slideshow starts on the title slide using the same fictional summary as the teacher overview', async () => {
  const scenario = scenarios.find(s => s.id === 'eval-slideshow');
  const results = scenarios.find(s => s.id === 'eval-resultater');
  assert.equal(scenario.route, results.route + '/slideshow');
  assert.equal(scenario.link.path, '/teacher/eval');
  assert.equal(scenario.selector, '.slideshow-shell');
  assert.equal(scenario.ready, ".slideshow-slide[data-kind='title']");
  assert.ok(browserSeed(scenario).token);
  const slides = createCaptureFixtures(scenario.id);
  const overview = createCaptureFixtures(results.id);
  const evaluation = '/api/teacher/eval/evaluations/demo42';
  for (const path of [evaluation, evaluation + '/results/summary']) {
    const reply = await slides(path);
    assert.equal(reply.status, 200);
    assert.deepEqual(reply, await overview(path));
  }
});

test('LUP City opens a populated city for the capture account without enabling it on other dashboards', async () => {
  const scenario = scenarios.find(s => s.id === 'lup-city');
  assert.equal(scenario.route, '/games/city');
  assert.equal(scenario.selector, '.city-app dialog.portrait');
  const user = JSON.parse(Buffer.from(browserSeed(scenario).token.split('.')[1], 'base64url'));
  const request = createCaptureFixtures(scenario.id);
  const city = JSON.parse((await request('/api/city/open', 'POST')).body);
  assert.equal(city.subject, user.sub);
  assert.deepEqual(city, JSON.parse((await request('/api/city/me')).body));
  assert.deepEqual(city.state.buildings.filter(b => b.hired).map(b => b.id), [0, 1, 2]);
  assert.equal(city.state.inventory.length, 12);
  assert.equal(city.state.calculatedAt, city.serverTime);
  assert.equal(Date.parse(city.state.activeUntil) - Date.parse(city.serverTime), 86400000);
  assert.equal(JSON.parse((await request('/api/city/card')).body).coins, city.state.coins);
  assert.equal(JSON.parse(fixtureResponse('/api/city/card').body).showCard, false);
  assert.equal(fixtureResponse('/api/city/open', 'POST').status, 404);
});

test('fixtures and metadata use matching hold/workspace IDs and safe stable filenames', () => {
  assert.equal(scenarios.length, 117);
  const active = new URL(scenarios.find(s => s.id === 'videnstjek-hints').route, 'https://example.test');
  const path = '/api/knowledge-checks/publications/' + active.pathname.split('/').pop();
  const exercise = JSON.parse(fixtureResponse(path).body);
  assert.equal(exercise.characterHost.slug, 'knud');
  const started = JSON.parse(fixtureResponse(path + '/attempts/' + active.searchParams.get('forsog')).body);
  assert.equal(started.id, exercise.activeAttemptId);
  assert.equal(started.questions.length, exercise.questionCount);
  assert.equal(started.questions[0].correctOptions, undefined);
  const live = scenarios.find(s => s.id === 'klassespil-lobby');
  const room = JSON.parse(fixtureResponse('/api/knowledge-checks/live/435812').body);
  assert.equal(live.route, `/videnstjek/live/${room.code}/vaert`);
  assert.equal(room.playerCount, room.players.length);
  assert.equal(scenarios.find(s => s.id === 'klassespil-elev').guest, true);
  const review = new URL(scenarios.find(s => s.id === 'videnstjek-gennemgang').route, 'https://example.test');
  const root = '/api/knowledge-checks/publications/' + review.pathname.split('/').pop();
  const attempt = JSON.parse(fixtureResponse(root + '/attempts/' + review.searchParams.get('forsog')).body);
  assert.equal(attempt.questions.length, JSON.parse(fixtureResponse(root).body).questionCount);
  assert.equal(attempt.results.filter(row => row.correct).length, attempt.score);
  const practice = scenarios.find(s => s.id === 'videnstjek');
  assert.equal(practice.route, '/videnstjek');
  assert.equal(practice.link.path, practice.route);
  const catalog = JSON.parse(fixtureResponse('/api/knowledge-checks').body);
  assert.ok(scenarios.find(s => s.id === 'klassespil').route.endsWith(catalog.publications[0].id));
  assert.equal(catalog.history[0].publicationId, catalog.publications[0].id);
  assert.ok(catalog.history[0].score < catalog.history[0].questionCount);
  const tools = scenarios.find(s => s.id === 'find-underviservaerktoejer');
  assert.equal(tools.route, '/teacher/tools');
  assert.equal(tools.link.path, tools.route);
  assert.equal(tools.ready, '.teacher-tools .teacher-hold-shortcuts a');
  assert.ok(!tools.guest);
  const flashcards = scenarios.find(s => s.id === 'flashkort-h2');
  assert.equal(flashcards.route, '/flashkort');
  assert.equal(flashcards.link.path, flashcards.route);
  assert.equal(flashcards.guest, true);
  const evaluation = scenarios.find(s => s.id === 'anonym-evaluering');
  assert.equal(evaluation.route, '/eval');
  assert.equal(evaluation.link.path, evaluation.route);
  assert.equal(evaluation.guest, true);
  const teacher = scenarios.find(s => s.id === 'eval-underviser');
  assert.equal(teacher.route, '/teacher/eval');
  assert.equal(teacher.link.path, teacher.route);
  assert.ok(!teacher.guest);
  const list = JSON.parse(fixtureResponse('/api/teacher/eval/evaluations').body);
  assert.deepEqual(list.map(row => row.status), ['OPEN', 'DRAFT', 'CLOSED']);
  assert.equal(scenarios.find(s => s.id === 'teacher-trial').route, '/proev-som-elev');
  assert.equal(scenarios.find(s => s.id === 'project-log-feedback').ready, '.log-feedback .send-feedback');
  assert.equal(scenarios.find(s => s.id === 'sql-joins-lab').route, '/sql/joins.html');
  assert.equal(scenarios.find(s => s.id === 'oplev-lup').route, '/oplev');
  assert.equal(scenarios.find(s => s.id === 'flyv-med-lupp').route, '/uden-panik');
  const flight = scenarios.find(s => s.id === 'flyveruten');
  assert.equal(flight.route, '/flyveruten');
  assert.equal(flight.link.path, flight.route);
  assert.equal(flight.selector, '.atlas .stage');
  assert.equal(flight.ready, '.atlas.flying .map-open');
  assert.equal(scenarios.find(s => s.id === 'profile-account').route, '/profile#konto');
  assert.equal(scenarios.find(s => s.id === 'ctf').route, '/ctf');
  assert.equal(JSON.parse(fixtureResponse('/api/ctf-status').body), true);
  assert.equal(JSON.parse(fixtureResponse('/api/ctf/me').body).alias, 'Nordlys');
  assert.equal(JSON.parse(fixtureResponse('/api/ctf/events').body).events[0].myTeamName, 'Team Nord');
  assert.equal(scenarios.find(s => s.id === 'samspil-software').route, '/samspil/software');
  assert.equal(scenarios.find(s => s.id === 'student-cv').route, '/student/cv?samspil=1');
  assert.equal(JSON.parse(fixtureResponse('/api/me/cv').body).subject, ids.teacher);
  const nativeTest = scenarios.find(scenario => scenario.id === 'samspil-test');
  assert.equal(nativeTest.route, '/samspil');
  assert.equal(nativeTest.link.path, nativeTest.route);
  const samspil = scenarios.find(scenario => scenario.id === 'samspil-cv');
  assert.equal(samspil.route, '/profile#samspil');
  assert.equal(samspil.link.path, samspil.route);
  assert.deepEqual(JSON.parse(fixtureResponse('/api/me/samspil').body),
    { subject: ids.teacher, result: { code: 'ISTP', length: 60, createdAt: FIXED_TIME } });
  const characterSlides = scenarios.find(scenario => scenario.id === 'karakter-slides');
  assert.equal(characterSlides.route, '/characters/bilbo#slides');
  assert.equal(characterSlides.link.path, characterSlides.route);
  const knud = scenarios.find(scenario => scenario.id === 'knud');
  assert.equal(knud.route, '/characters/knud');
  assert.equal(knud.link.path, knud.route);
  assert.equal(JSON.parse(fixtureResponse('/api/knowledge-checks/characters/knud').body)[0].questionCount, 6);
  const posters = scenarios.find(scenario => scenario.id === 'karakter-plakater');
  assert.equal(posters.route, '/characters/knud#plakater');
  assert.equal(posters.link.path, posters.route);
  assert.equal(posters.selector, '.character-posters');
  const uptime = scenarios.find(scenario => scenario.id === 'uptimedaddy');
  assert.equal(uptime.route, '/characters/uptimedaddy');
  assert.equal(uptime.link.path, uptime.route);
  assert.equal(JSON.parse(fixtureResponse('/api/knowledge-checks/characters/uptimedaddy').body)[0].questionCount, 6);
  assert.equal(new Set(scenarios.map(scenario => scenario.id)).size, scenarios.length);
  for (const scenario of scenarios) assert.match(scenario.id, /^[a-z0-9]+(?:-[a-z0-9]+)*$/);
  const route = scenarios.find(scenario => scenario.id === 'hold-overview').route;
  assert.equal(route, `/courses/${ids.workspace}`);
  const workspace = JSON.parse(fixtureResponse(`/api/hold-workspace/${ids.workspace}`).body);
  assert.equal(workspace.holdId, ids.hold);
  assert.equal(scenarios.find(scenario => scenario.id === 'hold-klassequiz').route, `${route}?view=quiz`);
  assert.equal(JSON.parse(fixtureResponse(`/api/knowledge-checks/live/holds/${workspace.holdId}`).body)[0].code, '435812');
  assert.equal(JSON.parse(fixtureResponse('/api/notebooks/mine', 'POST').body).ownerSub, ids.teacher);
  const art = scenarios.find(scenario => scenario.id === 'character-artwork');
  assert.equal(art.route, '/emojis');
  const { items } = JSON.parse(fixtureResponse('/api/character-artwork?characterSlug=chameleon').body);
  assert.deepEqual(items.map(item => item.kind), ['cover', 'image']);
  assert.ok(items.every(item => item.notebookTitle.includes('Eksempelforløb') && item.sourceHref.startsWith('/notes/')));
  assert.equal(fixtureResponse(`${items[0].imageUrl}?thumbnail=true`).contentType, 'image/webp');
  assert.deepEqual(JSON.parse(fixtureResponse('/api/character-artwork?characterSlug=raymond').body).items, []);
  const arcade = scenarios.find(scenario => scenario.id === 'arcade-result');
  assert.equal(arcade.route, '/games#lup-arcade');
  assert.deepEqual(arcade.link, { path: '/games#lup-arcade', label: 'Åbn LUP Arcade' });
  assert.equal(arcade.theme, 'arcade');
  assert.equal(arcade.selector, "[data-arcade-play='stack']");
  assert.equal(scenarios.find(scenario => scenario.id === 'birthday-cake').exclusive, true);
  const cakeHighscores = scenarios.find(scenario => scenario.id === 'birthday-cake-highscores');
  assert.equal(cakeHighscores.exclusive, true);
  assert.equal(cakeHighscores.selector, '[data-cake-highscores] .cake-highscore-card');
  assert.equal(cakeHighscores.theme, 'birthday');
  const roamingHare = scenarios.find(scenario => scenario.id === 'easter-hare-roaming');
  assert.equal(roamingHare.route, '/library#lup-easter');
  assert.equal(roamingHare.theme, 'easter');
  assert.equal(roamingHare.ready, '.seasonal-hare:not([hidden])');
  for (const [theme, ready] of [['birthday', '.lup-seasonal-particle:not([hidden])'],
    ['valentine', '.lup-seasonal-particle:not([hidden])'], ['easter', '.seasonal-hare:not([hidden])']]) {
    const atmosphere = scenarios.find(scenario => scenario.id === theme + '-atmosphere');
    assert.equal(atmosphere.theme, theme);
    assert.equal(atmosphere.route, '/library#lup-' + theme);
    assert.equal(atmosphere.ready, ready);
  }
  assert.equal(classifyCaptureRequest({ url: 'http://web:3000/games', navigation: true }, base), 'static');
});

test('the isolated arcade fixture replays real inputs and publishes only inside its browser context', async () => {
  const first = createCaptureFixtures(), second = createCaptureFixtures();
  const challenge = JSON.parse((await first('/api/arcade/stack/runs', 'POST')).body);
  assert.equal(challenge.seed, 42);
  assert.equal(challenge.rulesVersion, 'logo-stack-1');
  const finishPath = `/api/arcade/stack/runs/${challenge.id}/finish`;
  const replay = { rulesVersion: challenge.rulesVersion, steps: 0,
    inputs: Array.from({ length: 8 }, () => ({ step: 0, action: 'drop' })) };
  assert.equal((await second(finishPath, 'POST', JSON.stringify(replay))).status, 404);
  const result = await first(finishPath, 'POST', JSON.stringify(replay));
  assert.equal(result.status, 200);
  assert.deepEqual(JSON.parse(result.body), { score: 160, durationMs: 0, level: 1 });
  assert.deepEqual(await first(finishPath, 'POST', JSON.stringify(replay)), result);
  assert.equal((await first(finishPath, 'POST', JSON.stringify({ ...replay, steps: 1 }))).status, 409);
  const board = JSON.parse((await first('/api/arcade/stack/leaderboard')).body);
  assert.equal(board.me.rank, 2);
  assert.equal(board.me.score, 160);
  assert.equal(board.me.displayName, 'Underviser QA');
  assert.equal(board.points.filter(player => player.isMe).length, 1);
  assert.equal(JSON.parse((await second('/api/arcade/stack/leaderboard')).body).me.score, 40);
  assert.deepEqual(JSON.parse((await first('/api/arcade/breaker/leaderboard')).body), { points: [], me: null });
  assert.deepEqual(JSON.parse((await first('/api/arcade/snake/leaderboard')).body), { points: [], times: [], me: null });
  assert.equal(JSON.stringify(board).includes('@'), false);
});

test('arcade capture mutations never call a real API and cannot submit client points or incomplete games', async () => {
  let staticCalls = 0;
  const fixtures = createCaptureFixtures();
  const handler = createCaptureRouteHandler({ baseUrl: base, fixtures, readStatic: () => { staticCalls++; throw new Error('not expected'); } });
  const start = requestRoute('http://web:3000/api/arcade/stack/runs', 'POST');
  await handler(start);
  const challenge = JSON.parse(start.seen.fulfilled.body);
  const url = `http://web:3000/api/arcade/stack/runs/${challenge.id}/finish`;
  for (const body of [null, '{}', '{broken', JSON.stringify({ rulesVersion: 'logo-stack-1', steps: 1, inputs: [] }),
    JSON.stringify({ rulesVersion: 'logo-stack-1', steps: 0, inputs: [], score: 99999 }),
    JSON.stringify({ rulesVersion: 'logo-stack-1', steps: 180001, inputs: [] }),
    JSON.stringify({ rulesVersion: 'logo-stack-1', steps: 2, inputs: [{ step: 2, action: 'drop' }, { step: 1, action: 'drop' }] })]) {
    const invalid = requestRoute(url, 'POST', false, body);
    await handler(invalid);
    assert.equal(invalid.seen.fulfilled.status, 400);
  }
  const unknown = requestRoute('http://web:3000/api/arcade/private', 'POST');
  await handler(unknown);
  assert.equal(unknown.seen.fulfilled.status, 404);
  assert.equal(staticCalls, 0);
});

test('easter capture points stay in one fictional browser context and duplicate clicks count once', async () => {
  const first = createCaptureFixtures(), second = createCaptureFixtures();
  const spawn = JSON.parse((await first('/api/easter-hunt/encounter', 'POST')).body);
  assert.equal(spawn.egg.rarity, 'epic');
  assert.equal(spawn.egg.points, 8);
  const claimPath = '/api/easter-hunt/encounters/' + spawn.egg.id + '/claim';
  const initial = JSON.parse((await first('/api/easter-hunt')).body);
  const claimed = JSON.parse((await first(claimPath, 'POST')).body);
  assert.equal(claimed.summary.points, initial.points + 8);
  assert.equal(claimed.summary.eggs, initial.eggs + 1);
  assert.equal(claimed.summary.globalEggs, initial.globalEggs + 1);
  const epicCount = counts => counts.find(({ rarity }) => rarity === 'epic').count;
  assert.equal(epicCount(claimed.summary.eggCounts), epicCount(initial.eggCounts) + 1);
  assert.equal(epicCount(claimed.summary.globalEggCounts), epicCount(initial.globalEggCounts) + 1);
  assert.deepEqual(claimed.summary.leaders.find(player => player.isMe).eggCounts, claimed.summary.eggCounts);
  assert.equal(claimed.alreadyCollected, false);
  const repeated = JSON.parse((await first(claimPath, 'POST')).body);
  assert.equal(repeated.alreadyCollected, true);
  assert.equal(repeated.summary.points, claimed.summary.points);
  assert.deepEqual(repeated.summary.globalEggCounts, claimed.summary.globalEggCounts);
  assert.equal(JSON.parse((await second('/api/easter-hunt')).body).points, initial.points);
  assert.equal(JSON.parse((await first('/api/easter-hunt/encounter', 'POST')).body).egg, null);
  assert.equal(JSON.stringify(claimed.summary).includes('@'), false);
});

test('cake capture scores come from actual completed inputs and remain isolated', async () => {
  const first = createCaptureFixtures(), second = createCaptureFixtures();
  const challenge = JSON.parse((await first('/api/arcade/cake/runs', 'POST')).body);
  const path = `/api/arcade/cake/runs/${challenge.id}/finish`;
  const input = { rulesVersion: 'birthday-cake-1', steps: 0,
    inputs: [{ step: 0, action: 'drop' }, { step: 0, action: 'drop' }] };
  assert.equal((await second(path, 'POST', JSON.stringify(input))).status, 404);
  const result = await first(path, 'POST', JSON.stringify(input));
  assert.equal(result.status, 200);
  assert.deepEqual(JSON.parse(result.body), { score: 10, durationMs: 0, level: 1 });
  assert.deepEqual(await first(path, 'POST', JSON.stringify(input)), result);
  assert.equal((await first(path, 'POST', JSON.stringify({ ...input, steps: 1 }))).status, 409);
  const board = JSON.parse((await first('/api/arcade/cake/leaderboard')).body);
  assert.equal(board.me.score, 10);
  assert.equal(board.me.level, 1);
  assert.equal(board.points.filter(row => row.isMe).length, 1);
  assert.equal(JSON.parse((await second('/api/arcade/cake/leaderboard')).body).me, null);
  assert.equal(JSON.stringify(board).includes('@'), false);
});

test('cake captures reject client points and unfinished or invalid replays without network access', async () => {
  const fixture = createCaptureFixtures();
  const challenge = JSON.parse((await fixture('/api/arcade/cake/runs', 'POST')).body);
  const path = `/api/arcade/cake/runs/${challenge.id}/finish`;
  for (const body of [null, '{}', '{broken', JSON.stringify({ rulesVersion: 'birthday-cake-1', steps: 2, inputs: [] }),
    JSON.stringify({ rulesVersion: 'birthday-cake-1', steps: 0, inputs: [], score: 99999 }),
    JSON.stringify({ rulesVersion: 'birthday-cake-1', steps: 1, inputs: [{ step: 2, action: 'drop' }] }),
    JSON.stringify({ rulesVersion: 'birthday-cake-1', steps: 180001, inputs: [] })])
    assert.equal((await fixture(path, 'POST', body)).status, 400);
});
