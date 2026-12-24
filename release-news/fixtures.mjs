/** Fictional, deterministic browser data. This module never reads environment secrets or calls a network. */
import homeGame from './home-game-fixture.cjs';
import { createArcadeFixture } from './arcade-fixture.mjs';
import { createCakeFixture } from './cake-fixture.mjs';
import { readFileSync } from 'node:fs';

const slideRoot = new URL('../api/Slides/', import.meta.url);
const slideCatalog = JSON.parse(readFileSync(new URL('catalog.json', slideRoot), 'utf8'));
const slideCovers = new Map(slideCatalog.map(({ slug, cover }) =>
  [`slides/${slug}/files/${cover}`, new URL(`${slug}/${cover}`, slideRoot)]));

export const FIXED_TIME = '2026-11-09T09:00:00.000Z';
export const fixtureId = number => `${String(number).padStart(8, '0')}-0000-4000-8000-000000000001`;
export const ids = Object.freeze({ workspace: fixtureId(11), hold: fixtureId(22), course: fixtureId(33),
  quest: fixtureId(44), submission: fixtureId(55), revision: fixtureId(56), file: fixtureId(57),
  groupSet: fixtureId(66), page: fixtureId(77), group: fixtureId(78), student: fixtureId(88), teacher: fixtureId(89), notebook: fixtureId(90) });
const { workspace: W, hold: H, course: C, quest: Q, submission: S, revision: R, file: F,
  groupSet: SET, page: P, group: G, student: U, teacher: T, notebook: N } = ids;
const stamp = FIXED_TIME;
// A Yjs document containing one fictional teaching paragraph; generated once from a fixed client id.
const documentSnapshot = 'AQmy8hkABwEOZG9jdW1lbnQtc3RvcmUDCmJsb2NrR3JvdXAHALLyGQADDmJsb2NrQ29udGFpbmVyBwCy8hkBAwlwYXJhZ3JhcGgHALLyGQIGBACy8hkDjAFGb3JiaW5kIHNlbnNvcmVuLCBzZW5kIG3DpWxpbmdlbiBtZWQgTVFUVCwgb2cgZm9ya2xhciBodm9yZGFuIGRhdGEgZW5kZXIgaSBkaXQgZGFzaGJvYXJkLiBEb2t1bWVudMOpciDDqXQgdmFsZyBvZyBhZnByw7h2IGzDuHNuaW5nZW4gc2FtbWVuLigAsvIZAg9iYWNrZ3JvdW5kQ29sb3IBdwdkZWZhdWx0KACy8hkCCXRleHRDb2xvcgF3B2RlZmF1bHQoALLyGQINdGV4dEFsaWdubWVudAF3BGxlZnQoALLyGQECaWQBdwxjYXB0dXJlLW5vdGUA';
const members = ['Anna Nielsen', 'Emil Hansen', 'Noor Ali', 'Oscar Lund', 'Freja Madsen', 'Malik Jensen']
  .map((displayName, index) => ({ id: fixtureId(100 + index), userSub: index === 0 ? U : fixtureId(200 + index),
    displayName, groupIds: [fixtureId(78 + Math.floor(index / 2))] }));
const groups = [0, 1, 2].map(index => ({ id: fixtureId(78 + index), holdId: H, name: ['Raske oddere', 'Kvikke ræve', 'Modige ugler'][index],
  version: 2, groupSetId: SET, members: members.slice(index * 2, index * 2 + 2) }));
const sets = [{ id: SET, holdId: H, name: 'Projektgrupper · november', archived: false, version: 2, groupCount: 3, memberCount: 6 },
  { id: fixtureId(67), holdId: H, name: 'Makkerpar · oktober', archived: true, version: 1, groupCount: 3, memberCount: 6 }];
const quests = [{ id: Q, holdId: H, title: 'Byg et dashboard til jeres sensor',
  description: 'Vis sensordata i et dashboard, forklar datamodellen, og vedhæft kode og en kort evaluering.',
  submissionMode: 'group', published: true, deadlineUtc: '2026-11-06T12:00:00Z', canManage: true,
  kind: 'main', groupSetId: SET, required: true, audience: { mode: 'hold' }, allowedGroupIds: groups.map(group => group.id) },
  { id: fixtureId(45), holdId: H, title: 'Projektugens refleksion', description: 'Hvad lærte du i dag, og hvad er dit næste skridt?',
    submissionMode: 'individual', published: true, deadlineUtc: '2026-11-10T12:00:00Z', canManage: true,
    kind: 'daily', required: true, audience: { mode: 'hold' } }];
const file = { id: F, originalName: 'Sensor-dashboard.pdf', contentType: 'application/pdf', sizeBytes: 148320 };
const submission = { id: S, questId: Q, groupId: G, state: 'changes-requested', version: 3,
  draftText: 'Vi har samlet sensordata i et dashboard og dokumenteret datamodellen.', draftFiles: [file],
  revisions: [{ id: R, number: 1, text: 'Datamodellen adskiller sensor, måling og tidspunkt.', submittedBySub: U,
    submittedAtUtc: '2026-11-06T11:40:00Z', files: [file], participants: members.slice(0, 2).map(member => ({ membershipId: member.id, userSub: member.userSub, displayName: member.displayName })),
    feedback: [{ id: fixtureId(59), teacherSub: T, text: 'En klar datamodel. Forklar også, hvad der sker, når sensoren mister forbindelsen.',
      decision: 'changes-requested', createdAtUtc: '2026-11-07T10:15:00Z', attachments: [] }] }], canEdit: false, canReview: true };
const progress = { expected: 6, delivered: 4, missing: 2, overdue: 2, pendingReview: 2, approved: 2, changesRequested: 2, drafts: 1, ungrouped: 0 };
const overview = { holdId: H, generatedAtUtc: stamp, requiredProgress: progress, quests: [{ questId: Q,
  title: quests[0].title, kind: 'main', submissionMode: 'group', published: true, required: true, deadlineUtc: quests[0].deadlineUtc,
  groupSetId: SET, groupSetName: sets[0].name, progress, reviewTasks: 2, upcoming: false,
  members: members.map((member, index) => ({ membershipId: member.id, displayName: member.displayName,
    state: ['changes-requested', 'changes-requested', 'approved', 'approved', 'draft', 'missing'][index], overdue: index >= 4,
    submittedLate: false, ungrouped: false, submissionId: index < 4 ? S : null, groupId: groups[Math.floor(index / 2)].id,
    groupName: groups[Math.floor(index / 2)].name, submittedAtUtc: index < 4 ? '2026-11-06T11:40:00Z' : null, revisionNumber: index < 4 ? 1 : null, isCurrentRevision: index < 4 })) }] };
const calendar = [{ id: fixtureId(62), holdId: H, title: 'Workshop: MQTT og sensordata', description: 'Vi forbinder sensoren og afprøver MQTT.',
  startUtc: '2026-11-09T08:00:00Z', endUtc: '2026-11-09T11:00:00Z', location: 'Lokale 204', kind: 'workshop', version: 1 },
  { id: fixtureId(63), holdId: H, title: 'Fælles kodegennemgang', description: 'Vis løsningen, og giv konkret feedback.',
    startUtc: '2026-11-11T09:00:00Z', endUtc: '2026-11-11T11:00:00Z', location: 'Værkstedet', kind: 'teaching', version: 1 }];
const materials = [{ id: fixtureId(61), holdId: H, fileAssetId: F, title: 'Sensorens datablad og forbindelser',
  description: 'Datablad og forslag til den første afprøvning.', published: true, createdAtUtc: stamp }];
const resources = [{ resourceId: P, kind: 'page', title: 'Fra sensor til dashboard', published: true, parentPageId: null },
  { resourceId: Q, kind: 'quest', title: quests[0].title, published: true },
  { resourceId: materials[0].id, kind: 'material', title: materials[0].title, published: true, fileAssetId: F }];
const course = { id: C, holdId: H, title: 'Fra sensor til dashboard', description: 'Byg en samlet IoT-løsning fra måling til dashboard.',
  learningObjectives: 'Forbind en sensor, send målinger med MQTT, og forklar datamodellen.', startsOn: '2026-11-09',
  endsOn: '2026-11-20', published: true, archived: false, version: 2, resources };
const page = { id: P, holdId: H, title: course.title, parentPageId: null, updatedAtUtc: stamp,
  publishedAtUtc: '2026-11-06T08:00:00Z', hasUnpublishedChanges: false };
const characterArtwork = [
  { kind: 'cover', pageTitle: 'Velkommen til Machine Learning', staticPath: '/images/characters/chameleon/scenes/data-garden.webp' },
  { kind: 'image', pageTitle: 'Træning og test af en model', staticPath: '/images/characters/chameleon/scenes/workshop.webp' },
].map(({ kind, pageTitle, staticPath }, index) => {
  const id = fixtureId(510 + index);
  const sourceId = fixtureId(512 + index);
  return { staticPath, item: { id, characterSlug: 'chameleon', kind, sourceKind: 'notion-page', sourceId,
    notebookTitle: 'Machine Learning · Eksempelforløb', pageTitle, sourceHref: `/notes/${sourceId}?published=true`,
    createdAtUtc: stamp, imageUrl: `/api/character-artwork/${id}/content` } };
});
const workspace = { courseId: W, holdId: H, name: 'H3 · Programmering', description: 'Holdets undervisning og projekter',
  canManage: true, memberCount: 6, groupCount: 3, materialCount: 1, pendingReviews: 2, questCount: 2, draftQuestCount: 0,
  pages: [page], agenda: [{ id: calendar[0].id, title: calendar[0].title, startUtc: calendar[0].startUtc, kind: 'event', location: 'Lokale 204' }],
  reviews: [{ questId: Q, title: quests[0].title, count: 2 }], lectioKeys: ['H3-2026'], progress,
  courses: [{ id: C, title: course.title, description: course.description, startsOn: course.startsOn, endsOn: course.endsOn, published: true }], groupSetCount: 2 };
const student = { lectioId: 'qa-anna', name: 'Anna Nielsen', className: 'H3 · Programmering', school: 'Mercantec', status: 'I skole',
  workplace: { name: 'Eksempelvirksomhed' }, vuf: { earned: 12, required: 10, ok: true },
  h6: { level: 'H3', name: 'Programmering', startDate: '2026-11-02', endDate: '2026-12-11' },
  forloeb: { name: 'H3', startDate: '2026-11-02', endDate: '2026-12-11' },
  schoolPeriods: [{ name: 'H3', startDate: '2026-11-02', endDate: '2026-12-11' }] };
const plan = { className: student.className, schoolPeriods: [{ name: 'H2', startDate: '2026-04-06', endDate: '2026-05-15' },
  ...student.schoolPeriods, { name: 'H4', startDate: '2027-03-01', endDate: '2027-04-09' }] };
const templates = [['Dagens refleksion', 'daily'], ['Min uge i værkstedet', 'weekly'], ['En god idé at gemme', 'free']]
  .map(([title, cadence], index) => ({ id: fixtureId(300 + index), documentId: fixtureId(300 + index), title, cadence, isActive: true, version: 1, updatedAtUtc: stamp }));
// The same fictional group and stable roster drive both the project and its notebook.
const projectPages = ['Fælles forside', ...groups[0].members.map(m => m.displayName)].map((title, i) => ({
  id: fixtureId(510 + i), title, membershipId: groups[0].members[i - 1]?.id ?? null,
  formerMember: false, isMyPage: false, updatedAtUtc: new Date(Date.parse(stamp) - i * 3600000).toISOString(),
  revision: [8, 2, 4][i], lastEditedByName: groups[0].members[i === 1 ? 0 : 1].displayName
}));
const projectNotes = projectPages.map((entry, i) => ({ ...entry, notebookId: fixtureId(509),
  parentPageId: i ? projectPages[0].id : null, kind: i ? 'project-member' : 'project', tags: [] }));
const project = {
  id: G, holdId: H, workspaceId: W, holdName: workspace.name, className: 'H3', plan: 'Hovedforløb 3',
  groupName: groups[0].name, groupVersion: groups[0].version, setName: sets[0].name, title: 'Klima i klasselokalet',
  description: 'Vi bygger en sensor, der måler temperatur og luftfugtighed i klasselokalet.',
  teacher: 'Sofie Dahl', startsOn: course.startsOn, endsOn: course.endsOn, version: 3,
  canManage: true, canEdit: false, members: groups[0].members.map(m => m.displayName),
  subjects: ['Programmering', 'Databaser'], courses: [{ id: C, title: course.title,
    goals: course.learningObjectives, selected: true, published: true }],
  coverId: fixtureId(513), videoCount: 0, pageCount: projectPages.length, gitStatus: 'ready',
  readmeStatus: 'synced', missingAccess: false, imported: false, gitPaused: false, processing: false,
  quests: [{ id: Q, title: 'Vis jeres sensordata i en video', deadlineUtc: '2026-11-20T13:00:00Z',
    video: true, published: true, submissionId: null, revision: 0,
    approvedMembers: [], feedbackCount: 0 }]
};
const projectRepo = `Mercantec-GHC/programmering-raske-oddere-${G.slice(0, 8)}`;
const projectReadme = `## ${project.title}

Sensoren sender temperatur og luftfugtighed til vores dashboard via MQTT.

### Opsætning

- Tilslut sensoren til ESP32.
- Vælg MQTT-server i \`src/appsettings.json\`.
- Start dashboardet med \`dotnet run --project src\`.`;
// Reuse the exact preview text to compute each file's size in bytes.
const projectFiles = new Map([
  ['.gitignore', 'bin/\nobj/\n.vs/\n'],
  ['Klima.slnx', '<Solution>\n  <Project Path="src/Klima.csproj" />\n  <Project Path="tests/Klima.Tests.csproj" />\n</Solution>'],
  ['README.md', projectReadme],
  ['src/appsettings.json', '{\n  "Mqtt": { "Server": "mqtt.example.test", "Topic": "skole/klima" }\n}'],
  ['src/Klima.csproj', '<Project Sdk="Microsoft.NET.Sdk.Web">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>'],
  ['src/Program.cs', `using Klima.Models;
using Microsoft.AspNetCore.Builder;
using System;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var sensor = new Sensor("Lokale 204");
var seneste = new Maaling(sensor, 21.5, 48, DateTime.UtcNow);

app.MapGet("/api/klima", () => seneste);

app.Run();`],
  ['src/Models/Maaling.cs', 'namespace Klima.Models;\n\npublic record Maaling(Sensor Sensor, double Temperatur, double Luftfugtighed, System.DateTime Tidspunkt);'],
  ['src/Models/Sensor.cs', 'namespace Klima.Models;\n\npublic record Sensor(string Lokale);'],
  ['tests/Klima.Tests.csproj', '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <ProjectReference Include="../src/Klima.csproj" />\n    <PackageReference Include="xunit" Version="2.9.3" />\n  </ItemGroup>\n</Project>'],
  ['tests/SensorTests.cs', 'using Klima.Models;\nusing Xunit;\n\npublic class SensorTests\n{\n    [Fact]\n    public void GemmerLokale() => Assert.Equal("204", new Sensor("204").Lokale);\n}']
]);
function projectEntries(path) {
  const prefix = path ? path + '/' : '';
  const folders = new Set(), files = [];
  for (const [file, text] of projectFiles) {
    if (!file.startsWith(prefix)) continue;
    const [name, child] = file.slice(prefix.length).split('/');
    if (child) folders.add(name);
    else files.push({ name, type: 'file', size: Buffer.byteLength(text) });
  }
  return [...Array.from(folders, name => ({ name, type: 'dir', size: 0 })), ...files];
}
const guideOptions = { teachers: [], organizations: [], draft: null, managedGit: true, managedTemplates: ['Mercantec-GHC/sensor-start'] };
const projectBoard = [project, ...groups.slice(1).map((group, i) => ({
  ...project, id: group.id, title: ['Lysstyring i værkstedet', 'Støjmåler til læsesalen'][i],
  groupName: group.name, groupVersion: group.version, members: group.members.map(member => member.displayName),
  gitStatus: i ? 'choice' : 'ready', readmeStatus: i ? '' : 'synced',
  coverId: i ? null : fixtureId(514), videoCount: i ? 0 : 1,
  quests: i ? project.quests : [{ ...project.quests[0], submissionId: S, revision: 1,
    approvedMembers: group.members.map(m => m.id), feedbackCount: 1 }]
}))];

// These generated fixture names use single-word subjects. The renamed repo has none.
function catalogRepo(title) {
  const subject = title === 'nordlys-station' ? null : title[0].toUpperCase() + title.split('-')[0].slice(1);
  return { kind: 'group', title, subject, isPublic: true, repositoryUrl: `https://github.com/Mercantec-GHC/${title}` };
}
const catalogGroup = (card, description, repo) => ({
  kind: 'group', title: card.title, description, groupName: card.groupName, subject: card.subjects[0],
  holdName: card.holdName, path: `/projects/group/${card.id}`, repositoryUrl: repo && `https://github.com/${repo}`,
  isPublic: !!repo, coverId: card.coverId, hasVideo: card.videoCount > 0
});
const gameEntry = (file, title, cover) => ({ kind: 'game', title,
  path: `/files/${fixtureId(file)}`, isPublic: false, coverUrl: cover && `/lup/assets/${cover}` });
const designEntry = (hold, holdName) => ({ kind: 'design', title: `Game Design · ${holdName}`, holdName,
  subject: 'Game Design', path: `/projects/game-design/${fixtureId(hold)}`, isPublic: false });
const projectCatalog = [
  catalogGroup(project, project.description, projectRepo),
  gameEntry(701, 'Skumringsøen', 'game-cover.jpg'),
  catalogGroup(projectBoard[1], 'Lyset følger dagslyset ved arbejdsbordet.', 'Mercantec-GHC/programmering-kvikke-raeve-00000079'),
  { ...catalogRepo('webudvikling-ivrige-pandaer-00000702'), title: 'Vagtskifte', groupName: 'Ivrige pandaer',
    description: 'En fælles kalender til værkstedets åbningstider.', subject: 'Webudvikling', holdName: 'H2 · Web og data',
    path: `/projects/group/${fixtureId(702)}`, coverId: fixtureId(715) },
  designEntry(703, 'Spilværkstedet'),
  catalogGroup(projectBoard[2], 'Et trafiklys viser, hvornår der er ro til fordybelse.', null),
  gameEntry(704, 'Banebyggeren', 'project-cover.jpg'),
  { ...catalogRepo('databaser-kreative-falke-00000705'), title: 'Hvem har lånt loddekolben?', groupName: 'Kreative falke',
    description: 'Søg efter udstyr, og se hvornår det kommer tilbage.', subject: 'Databaser', holdName: 'H2 · Web og data',
    path: `/projects/group/${fixtureId(705)}`, coverId: fixtureId(716), hasVideo: true },
  { kind: 'group', title: 'Togtider på væggen', groupName: 'Gyldne bævere', subject: 'Programmering',
    holdName: 'H1 · Programmering', path: `/projects/group/${fixtureId(706)}`, isPublic: false },
  designEntry(707, 'Digital fortælling'),
  gameEntry(708, 'Ordstien'),
  { ...catalogRepo('iot-glade-geparder-00000709'), title: 'Drivhuset passer sig selv', groupName: 'Glade geparder',
    description: 'Vanding tilpasset jordens fugtighed.', subject: 'IoT', holdName: 'Valgfag · IoT',
    path: `/projects/group/${fixtureId(709)}`, hasVideo: true },
  catalogRepo('databaser-skarpe-delfiner-ae9a1f02'),
  catalogRepo('webudvikling-modige-loever-ce200456'),
  catalogRepo('nordlys-station')
].map((item, index) => {
  if (item.kind === 'design') return item;
  const time = new Date(Date.parse(stamp) - index * 86400000);
  if (!item.path) time.setUTCHours(0, 0, 0, 0);
  return { ...item, createdAtUtc: time.toISOString() };
});
const publicCatalog = projectCatalog.filter(item => item.isPublic).map(item => ({
  ...catalogRepo(item.repositoryUrl.split('/').at(-1)), createdAtUtc: item.createdAtUtc.slice(0, 10) + 'T00:00:00.000Z'
}));

function deploymentFixture() {
  const at = seconds => new Date(Date.parse(FIXED_TIME) - seconds * 1000).toISOString();
  const attempt = (status, secondsAgo, duration) => ({
    status, createdAt: at(secondsAgo + 4), startedAt: at(secondsAgo),
    finishedAt: duration == null ? null : at(secondsAgo - duration),
    error: status === 'error' ? 'Projektet kunne ikke kompileres.' : null
  });
  const service = (name, key, state, responseMs, ...recent) => ({
    key, name, branch: 'main', environment: 'Produktion',
    latest: recent[0], recent, lastSuccess: recent.find(e => e.status === 'done') ?? null,
    addresses: [{ url: 'https://' + key + '.example.org', state, checkedAt: at(22), responseMs }]
  });
  const repo = (name, ...services) => ({
    fullName: 'Mercantec-GHC/' + name, url: 'https://github.com/Mercantec-GHC/' + name,
    manual: false, version: 0, services, addresses: []
  });
  const group = (id, title, holdName, groupName, ...repositories) => ({
    projectId: id ? fixtureId(id) : null, title, holdName, groupName, archived: false, repositories, addresses: []
  });
  return { canManage: true, dokployComplete: true, uptimeAvailable: true, fetchedAt: at(10), projects: [
    group(801, 'Klimastation', 'H3', 'Raske ræve', repo('klimastation',
      service('Dashboard', 'klima', 'online', 124, attempt('done', 102, 42), attempt('cancelled', 1240, 29)),
      service('Sensor-API', 'sensor', 'online', 86, attempt('error', 445, 27)))),
    group(802, 'Vagtskifte', 'H2', 'Ivrige pandaer', repo('vagtskifte',
      service('Vagtplan', 'vagter', 'offline', null, attempt('done', 780, 68)))),
    group(803, 'Værktøjsudlån', 'H2', 'Kreative falke', repo('udlaan',
      service('Booking', 'udlaan', 'online', 157, attempt('running', 205)))),
    group(804, 'Grønt lys', 'H1', 'Kvikke oddere'),
    group(null, 'Nordlys', null, null, repo('nordlys', service('Kort', 'nordlys', 'online', 95, attempt('done', 3540, 91))))
  ] };
}

const catalogCovers = new Map([
  [project.coverId, ['klasselokale.webp', characterArtwork[0].staticPath]],
  [fixtureId(514), ['værksted.webp', characterArtwork[1].staticPath]],
  [fixtureId(715), ['vagtskifte.webp', '/images/samspil-software.webp']],
  [fixtureId(716), ['udstyr.webp', '/images/samspil-vaerksted.webp']]
].map(([id, [originalName, contentUrl]]) => [`files/${id}/preview`, { id, kind: 'image', originalName,
  contentType: 'image/webp', sizeBytes: 120000, contentUrl, downloadUrl: contentUrl, expiresAtUtc: '2026-11-09T10:00:00Z' }]));

const notebookPages = [{ id: fixtureId(310), notebookId: N, title: 'Fra sensor til dashboard', parentPageId: null,
  kind: 'note', tags: ['iot'], periodStart: null, updatedAtUtc: stamp, revision: 1 },
  { id: fixtureId(311), notebookId: N, title: 'Datamodel og MQTT', parentPageId: fixtureId(310), kind: 'note', tags: ['iot'], periodStart: null, updatedAtUtc: stamp, revision: 1 }];
const actionItems = [{ kind: 'review', severity: 'important', holdId: H, workspaceId: W, courseId: C,
  resourceId: Q, submissionId: S, title: 'Giv feedback på sensorprojektet', holdName: workspace.name, deadlineUtc: null, count: 2, state: null, targetId: null },
  { kind: 'poll', severity: 'optional', holdId: H, workspaceId: W, courseId: C, resourceId: fixtureId(320),
    submissionId: null, title: 'Hvordan gik arbejdet i dag?', holdName: workspace.name, deadlineUtc: null, count: 1, state: null, targetId: null }];
export const avatarProfile = Object.freeze({ selectedAvatarId: 'bip01', ownedAvatarIds: ['starter', 'bip01', 'raymond'],
  gold: 320, level: 7, xp: 132, ownedItemIds: ['desk', 'bed', 'chair', 'plant', 'board'], canImportLegacy: false, revision: 1,
  unlockProgress: [{ avatarId: 'santa', requirementId: 'christmas-gift-recipients', current: 2, required: 3, isMet: false }] });

function json(body, status = 200) { return { status, contentType: 'application/json', body: JSON.stringify(body) }; }
export function browserSeed({ guest = false, pupil = false, theme = 'light' } = {}) {
  const encode = value => Buffer.from(JSON.stringify(value)).toString('base64url');
  const expiry = 2524608000; // A fixture identity only; no server ever receives this token.
  const account = pupil
    ? { sub: U, name: student.name, email: 'elev@example.test', role: 'Student' }
    : { sub: T, name: 'Underviser QA', email: 'underviser@example.test', role: 'Teacher' };
  return { fixedTime: FIXED_TIME, token: guest ? null : `${encode({ alg: 'none', typ: 'JWT' })}.${encode({
    ...account, login_method: 'microsoft-work', exp: expiry })}.fixture-only`,
  expiresAt: String(expiry), theme: ['christmas', 'newyear', 'hacker', 'arcade', 'birthday', 'valentine', 'easter'].includes(theme) ? theme : 'light', course: 'h3' };
}

// Anchor the timetable, submissions and school periods to the same clock as the browser.
function cityView() {
  const tiles = Array.from({ length: 12 }, (_, x) => ({ x, y: 4, kind: 'road' }));
  for (const [kind, cells] of Object.entries({
    road: [[4, 5], [4, 6], [6, 5], [6, 6]],
    tree: [[0, 1], [1, 0], [8, 1], [11, 0], [1, 6], [9, 6], [10, 7]],
    flower: [[3, 0], [7, 0], [2, 6], [5, 5], [11, 6]],
    fountain: [[5, 6]]
  })) for (const [x, y] of cells) tiles.push({ x, y, kind });
  const buildings = [0, 1, 2].map(id => ({
    id, x: 1 + id * 4, y: 2, hired: true, level: [50, 39, 29][id],
    bonusTicks: id === 1 ? 36 * 60 * 10_000_000 : 0, workUnits: (id + 1) * 4_000_000_000
  }));
  return {
    subject: T, cityId: fixtureId(990), name: 'Underviser QA', showCard: true, ranked: true,
    bonusesLeft: 2, holds: [{ id: H, name: workspace.name }], serverTime: stamp,
    state: {
      revision: 259, coins: 926740, totalEarned: 23880000, districts: 1, buildings, tiles,
      inventory: [20, 25, ...Array(10).fill(0)], reserved: Array(12).fill(0),
      produced: [2985058, 1990025, 1990000, ...Array(9).fill(0)], weekProduction: 2040000, week: 20261109,
      calculatedAt: stamp, activeUntil: '2026-11-10T09:00:00.000Z', bonusDay: 20261109, bonusesToday: 1
    }
  };
}

function pupilOverview(captureTime) {
  const now = new Date(captureTime).getTime();
  const at = minutes => new Date(now + minutes * 60_000).toISOString();
  const day = offset => at(offset * 1440).slice(0, 10);
  const period = (name, start) => ({ name, startDate: day(start), endDate: day(start + 39) });
  const current = period('H3', -7);
  const holds = [
    { holdId: H, forloebId: W, holdName: workspace.name, description: workspace.description },
    { holdId: fixtureId(922), forloebId: fixtureId(911), holdName: 'H3 · Databaser', description: 'SQL og datamodellering' }
  ].map(hold => ({ ...hold, forloebName: hold.holdName, createdAtUtc: at(-7 * 1440), memberCount: 0,
    unlinkedMemberCount: 0, lectioSources: [], canManage: false, isFavorite: false, templateSlug: 'h3', archived: false }));
  const actions = [
    { resourceId: Q, title: quests[0].title, submissionId: S, courseId: C, state: 'changes-requested', severity: 'important', deadlineUtc: at(240) },
    { resourceId: fixtureId(944), title: 'Skriv SQL til jeres målinger', submissionId: null, courseId: null, state: 'missing', severity: 'optional', deadlineUtc: at(2 * 1440 + 240) }
  ].map((item, i) => ({ ...item, kind: 'submission', count: 1, holdId: holds[i].holdId, workspaceId: holds[i].forloebId, holdName: holds[i].holdName }));
  return new Map([
    ['/api/holds/mine', holds],
    ['/api/calendar/holds', {
      holds: holds.map(({ holdId, forloebId, holdName }) => ({ holdId, forloebId, name: holdName, canManage: false })),
      events: [
        { ...calendar[0], startUtc: at(-30), endUtc: at(75), attendanceMode: 'physical' },
        { id: fixtureId(963), holdId: holds[1].holdId, title: 'Fra måling til database', description: 'Vi bygger tabeller til vores målinger.',
          startUtc: at(120), endUtc: at(210), location: 'Lokale 208', kind: 'teaching', version: 1, attendanceMode: 'physical' }
      ],
      deadlines: actions.map(({ resourceId, holdId, title, deadlineUtc }) => ({ questId: resourceId, holdId, title, deadlineUtc })),
      questChoices: []
    }],
    ['/api/me/actions', { generatedAtUtc: at(0), items: actions }],
    ['/api/me/favorite-shortcuts', { revision: fixtureId(940), items: [
      { href: '/courses/template/h3', title: 'Hovedforløb 3', description: 'Undervisningsplan og fag på H3.', icon: 'book' },
      { href: '/slides', title: 'Slides', description: 'Find præsentationer fra undervisningen.', icon: 'screen' }
    ] }],
    ['/api/lectio/me/student', { ...student, h6: { ...student.h6, startDate: current.startDate, endDate: current.endDate },
      forloeb: current, schoolPeriods: [current] }],
    [`/api/lectio/students/${student.lectioId}/studieplan`, { className: student.className,
      schoolPeriods: [period('H2', -217), current, period('H4', 112)] }]
  ]);
}

function pupilEvaluation() {
  const question = (id, type, text, options = {}) => ({
    id, stableKey: id, type, text, required: true,
    scaleMin: null, scaleMax: null, scaleLabels: [], matrixItems: [], choiceOptions: [], ...options,
  });
  const section = (id, title, order, questions) => ({
    id, stableKey: id, title, order,
    questions: questions.map((item, index) => ({ ...item, sectionId: id, order: index })),
  });
  const sections = [
    section('undervisning', 'Undervisningen', 0, [
      question('enighed', 'SCALE', 'Hvor enig er du?', {
        scaleMin: 1, scaleMax: 5, scaleLabels: ['Meget uenig', 'Uenig', 'Hverken eller', 'Enig', 'Meget enig'],
        matrixItems: ['Jeg får hjælp, når jeg har brug for det.', 'Jeg ved, hvad jeg skal lære.', 'Jeg kan følge med i gennemgangen.'],
      }),
      question('tempo', 'SINGLE_CHOICE', 'Hvordan passer tempoet dig?', { choiceOptions: ['For langsomt', 'Tilpas', 'For hurtigt'] }),
    ]),
    section('udbytte', 'Dit udbytte', 1, [
      question('arbejdsformer', 'MULTI_CHOICE', 'Hvad hjælper dig med at lære?', { choiceOptions: ['Øvelser', 'Videoer', 'Gruppearbejde', 'Fælles gennemgang'] }),
      question('projekt', 'YES_NO', 'Har du brugt det, du har lært, i dit projekt?', { choiceOptions: ['Ja', 'Nej'] }),
      question('traening', 'TEXT', 'Hvad vil du gerne øve mere?', { required: false }),
      question('forslag', 'TEXT', 'Hvad kan vi gøre bedre i næste forløb?', { required: false }),
    ]),
  ];
  return { id: 'midtvejs', code: 'DEMO42', title: 'Midtvejsevaluering', classLabel: 'GF2', open: true, status: 'OPEN',
    sections, questions: sections.flatMap(item => item.questions) };
}

function evaluationTemplate(id, name, description, updatedAt, structure) {
  return {
    id, name, description, createdBy: T, createdAt: '2026-10-19T08:00:00Z', updatedAt,
    structure: structure.map(({ title, stableKey, questions, showWhen }, order) => ({
      title, stableKey, order, showWhen,
      questions: questions.map(({ id, sectionId, ...question }, order) => ({ required: true, ...question, order })),
    })),
  };
}

const textQuestion = (stableKey, text) => ({ stableKey, type: 'TEXT', text, required: false });

function branchingTemplate() {
  const matrix = (stableKey, text, matrixItems) => ({
    stableKey, type: 'SCALE', text, matrixItems, scaleMin: 1, scaleMax: 4,
    scaleLabels: ['Helt uenig', 'Uenig', 'Enig', 'Helt enig'],
  });
  return evaluationTemplate('sti42', 'Evaluering af projektugen', 'Fortæl os om din oplevelse af projektugen.',
    '2026-12-14T08:00:00Z', [
      { stableKey: 'struktur', title: 'Ugens struktur', questions: [
        matrix('plan', 'Hvordan fungerede ugeplanen?', ['Jeg kendte dagens mål.', 'Jeg havde tid nok til opgaverne.']),
        textQuestion('overblik', 'Hvornår manglede du overblik over dagens opgaver?'),
        textQuestion('aendringer', 'Hvordan kunne vi ændre rækkefølgen af oplæg og øvelser, så du får mere tid til at afprøve det, du lige har lært?'),
      ] },
      { stableKey: 'laering', title: 'Din læring', questions: [
        matrix('udbytte', 'Hvad fik du ud af øvelserne?', ['Jeg lærte noget nyt.', 'Jeg kunne bruge det i projektet.']),
        textQuestion('oeve', 'Hvad vil du gerne øve dig mere på?'),
      ] },
      { stableKey: 'underviser', title: 'Underviseren', questions: [
        matrix('vejledning', 'Hvordan fungerede vejledningen?', ['Jeg kunne få hjælp.', 'Jeg forstod de råd, jeg fik.']),
        textQuestion('hjaelp', 'Hvad gjorde underviseren, som hjalp dig videre?'),
      ] },
      { stableKey: 'projekt', title: 'Det faglige projekt', questions: [
        textQuestion('opgave', 'Hvilken opgave lærte du mest af?'),
        textQuestion('gruppe', 'Hvad fungerede godt i gruppen?'),
        textQuestion('naeste', 'Hvad ville du gøre anderledes næste gang?'),
        matrix('loesning', 'Hvordan gik det med løsningen?', ['Jeg kan forklare vores valg.', 'Vi nåede vores mål.']),
      ] },
    ]);
}

function evaluationTemplates() {
  const { sections } = pupilEvaluation();
  return [
    evaluationTemplate('afslutning', 'Afslutning på projektforløb',
      'Få feedback på projektet og samarbejdet i grupperne.', '2026-12-10T09:00:00Z', [
        { stableKey: 'projekt', title: 'Dit projekt', questions: [
          { stableKey: 'maal', type: 'SCALE', text: 'Hvor enig er du?', scaleMin: 1, scaleMax: 5,
            scaleLabels: ['Meget uenig', 'Uenig', 'Hverken eller', 'Enig', 'Meget enig'],
            matrixItems: ['Jeg kendte kravene til projektet.', 'Jeg fik afprøvet nye teknikker.', 'Jeg kan forklare min løsning.'] },
          textQuestion('udfordring', 'Hvilken udfordring lærte du mest af?'),
          { stableKey: 'gruppe', type: 'YES_NO', text: 'Arbejdede du i en gruppe?', choiceOptions: ['Ja', 'Nej'] },
        ] },
        { stableKey: 'samarbejde', title: 'Samarbejde i gruppen',
          showWhen: { sourceKey: 'gruppe', op: 'choiceEquals', choiceIndexes: [0] }, questions: [
            { stableKey: 'fordeling', type: 'SINGLE_CHOICE', text: 'Hvordan fordelte I opgaverne?',
              choiceOptions: ['Vi skiftedes', 'Vi havde faste roller', 'Vi løste alt sammen'] },
            textQuestion('samarbejde-tips', 'Hvad gjorde det lettere at samarbejde?'),
          ] },
        { stableKey: 'fremad', title: 'Næste projekt', questions: [
          { stableKey: 'stoette', type: 'MULTI_CHOICE', text: 'Hvad vil du gerne have mere af næste gang?',
            choiceOptions: ['Eksempler', 'Vejledning', 'Arbejdstid', 'Feedback fra andre elever'] },
          textQuestion('behold', 'Hvad skal vi beholde fra dette forløb?'),
          textQuestion('aendring', 'Hvad ville du selv gøre anderledes?'),
        ] },
      ]),
    evaluationTemplate('kort', 'Kort feedback på dagens lektion',
      'Find ud af, hvad klassen gerne vil øve i morgen.', '2026-12-11T13:00:00Z', [
        { stableKey: 'dagens-time', title: 'Dagens lektion', questions: [
          { stableKey: 'selv', type: 'SINGLE_CHOICE', text: 'Kan du løse dagens opgave på egen hånd?',
            choiceOptions: ['Ja', 'Med lidt hjælp', 'Ikke endnu'] },
          textQuestion('mere', 'Hvad vil du gerne øve mere i morgen?'),
        ] },
      ]),
    evaluationTemplate('midtvejs', 'Midtvejsevaluering',
      'Justér tempo og arbejdsformer undervejs i forløbet.', '2026-12-14T08:00:00Z', sections),
  ];
}

function evaluationDraft(template) {
  const sections = template.structure.map(section => ({
    ...section, id: section.stableKey,
    questions: section.questions.map(question => ({
      scaleMin: null, scaleMax: null, scaleLabels: [], matrixItems: [], choiceOptions: [],
      ...question, id: question.stableKey, sectionId: section.stableKey,
    })),
  }));
  const questions = sections.flatMap(section => section.questions);
  return { id: 'byg42', title: template.name, classLabel: 'GF2', code: 'BYG42', status: 'DRAFT',
    createdAt: '2026-12-15T08:00:00Z', updatedAt: '2026-12-15T09:00:00Z',
    sections, questions, _count: { questions: questions.length, responses: 0 } };
}

function evaluationResults() {
  const { title, classLabel, status, code, sections, questions } = pupilEvaluation();
  const [scale, pace, methods, project, practice, suggestion] = questions;
  scale.matrixItems.push('Jeg kan bruge det, jeg lærer, i praksis.', 'Jeg har tid nok til at øve mig.');
  // Day in November, five ratings, pace, methods, project, optional comments.
  const sample = [
    [2, [5,3,2,5,4], 0, [0,1], 0, 'At skrive mine egne funktioner.'],
    [2, [5,4,4,4,2], 1, [0,2], 0, null, 'Sæt mere tid af til øvelserne.'],
    [3, [5,5,4,2,4], 1, [0,2], 0],
    [3, [4,3,2,4,2], 1, [0,3], 1, 'Fejlfinding i små programmer.'],
    [3, [4,4,4,2,4], 1, [1,2], 0, null, 'Vis et færdigt projekt i starten.'],
    [3, [5,5,4,4,1], 2, [2,3], 0],
    [4, [5,3,5,3,3], 1, [0,1], 0, 'At teste koden undervejs.'],
    [4, [5,4,4,5,1], 1, [0,1], 0, 'Løkker og lister.', 'Giv os en ekstra dag til projektet.'],
    [4, [5,5,3,3,3], 1, [0,2], 1],
    [4, [2,4,5,5,5], 1, [0,2], 0],
    [4, [4,4,4,4,2], 0, [0,3], 0, 'At dele store opgaver op i mindre dele.'],
    [4, [4,5,3,1,4], 1, [1,3], 0, null, 'Lad os prøve et eksempel fra en virksomhed.'],
    [4, [5,4,5,4,2], 1, [0,1], 0],
    [4, [5,5,4,2,4], 1, [0,1], 1, 'At læse fejlbeskeder.'],
    [5, [5,5,3,4,2], 1, [0,1], 0],
    [5, [5,4,5,3,3], 2, [0,2], 0, null, 'Hold en kort pause, så vi kan følge med i koden.'],
    [5, [3,5,4,4,1], 2, [0,3], 0, 'At bygge en lille app fra bunden.'],
    [5, [4,1,3,3,3], 1, [1,2], 0],
    [5, [4,4,5,5,5], 0, [1,3], 1, null, 'Flere ekstraopgaver til dem, der bliver hurtigt færdige.'],
    [6, [5,5,4,3,3], 1, [0,1], 0, 'At forklare min løsning for en makker.'],
  ];
  const responses = sample.map(([day, ratings, speed, choices, used, exercise, idea], index) => {
    const id = 'reply-' + (index + 1);
    const answer = (question, value) => ({ id: `${id}-${question.id}-${value.matrixItemIndex ?? 0}`, question,
      scaleValue: null, matrixItemIndex: null, choiceIndexes: [], textValue: null, ...value });
    const answers = ratings.map((scaleValue, matrixItemIndex) => answer(scale, { scaleValue, matrixItemIndex }));
    answers.push(answer(pace, { choiceIndexes: [speed] }), answer(methods, { choiceIndexes: choices }),
      answer(project, { choiceIndexes: [used] }));
    if (exercise) answers.push(answer(practice, { textValue: exercise }));
    if (idea) answers.push(answer(suggestion, { textValue: idea }));
    return { id, submittedAt: new Date(Date.UTC(2026, 10, day, 9, 3 * index)).toISOString(), answers };
  }).reverse();

  // Generate the summary from the same anonymous answers as the individual view.
  const mean = values => values.reduce((sum, value) => sum + value, 0) / values.length;
  const counts = (labels, values, min = 0) => Object.fromEntries(labels.map((_, i) =>
    [i + min, values.filter(value => value === i + min).length]));
  const totals = questions.map(({ id, type, text, matrixItems, scaleMin, scaleMax, scaleLabels, choiceOptions }) => {
    const answers = responses.flatMap(r => r.answers.filter(a => a.question.id === id));
    const common = { questionId: id, type, text, answerCount: answers.length };
    if (type === 'TEXT') return { ...common, texts: answers.map(a => a.textValue) };
    if (type === 'SCALE') {
      const rows = matrixItems.map((text, index) => {
        const values = answers.filter(a => a.matrixItemIndex === index).map(a => a.scaleValue);
        return { index, text, answerCount: values.length, average: mean(values), distribution: counts(scaleLabels, values, scaleMin) };
      });
      return { ...common, scaleMin, scaleMax, scaleLabels, matrixItems, rows, average: mean(answers.map(a => a.scaleValue)) };
    }
    const choices = answers.flatMap(a => a.choiceIndexes);
    const distribution = counts(choiceOptions, choices);
    return { ...common, choiceOptions, selectionCount: choices.length, distribution,
      options: choiceOptions.map((label, index) => ({ index, label, count: distribution[index] })) };
  });
  const id = 'demo42';
  const path = '/api/teacher/eval/evaluations/' + id;
  return new Map([
    [path, { id, title, classLabel, status, code, sections, questions, createdAt: '2026-11-02T08:00:00Z',
      updatedAt: '2026-11-02T09:00:00Z', _count: { questions: questions.length, responses: responses.length } }],
    [path + '/results/summary', { evaluationId: id, title, classLabel, status, totalResponses: responses.length, questions: totals }],
    [path + '/results/responses', responses],
  ]);
}

/** Every browser context gets its own fictional pending run and leaderboard. */
export function createCaptureFixtures(scenarioId, captureTime = FIXED_TIME) {
  const results = ['eval-resultater', 'eval-slideshow'].includes(scenarioId) ? evaluationResults() : null;
  const dashboard = scenarioId === 'elevoverblik' || scenarioId === 'student-preview' ? pupilOverview(captureTime) : null;
  const arcade = createArcadeFixture();
  const cake = createCakeFixture();
  let eggCollected = false;
  let awardOpened = false;
  const eggId = fixtureId(950);
  const eggKinds = ['common', 'rare', 'epic', 'golden'];
  const eggCounts = counts => eggKinds.map((rarity, index) => ({ rarity, count: counts[index] }));
  const easterEntry = (rank, displayName, isMe, counts) => ({
    rank, displayName, isMe, eggCounts: eggCounts(counts),
    eggs: counts.reduce((total, count) => total + count, 0),
    points: counts.reduce((total, count, index) => total + count * [1, 3, 8, 20][index], 0)
  });
  const easterSummary = () => {
    const me = easterEntry(2, 'Underviser QA', true, [4, 4, eggCollected ? 3 : 2, 0]);
    const leaders = [easterEntry(1, 'Pixel-Maja', false, [11, 2, 1, 1]), me,
      easterEntry(3, 'Kode-Karl', false, [5, 1, 2, 0])];
    const unnamed = [2, 1, 0, 0];
    const globalEggCounts = eggCounts(unnamed.map((count, index) =>
      count + leaders.reduce((total, player) => total + player.eggCounts[index].count, 0)));
    return { month: '2026-11', monthLabel: 'november 2026', points: me.points, eggs: me.eggs, eggCounts: me.eggCounts,
      rank: me.rank, needsProfileName: false, leaders, globalEggCounts,
      globalEggs: globalEggCounts.reduce((total, { count }) => total + count, 0),
      previousMonthLabel: 'oktober 2026', previousWinners: [easterEntry(1, 'Loop-Liva', false, [37, 5, 2, 3])] };
  };
  const studentProject = ['project-quests', 'project-logbook'].includes(scenarioId);
  const imagePreview = scenarioId === 'project-image-ai';
  let imageClaimed = false;
  const startsOn = '2026-11-02';
  const today = FIXED_TIME.slice(0, 10);
  let temporaryDisplay = false;
  return async (url, method = 'GET', body = null) => {
    const { pathname, searchParams } = new URL(url, 'http://fixture.invalid');
    if (scenarioId === 'lup-city') {
      if ((method === 'POST' && pathname === '/api/city/open') || (method === 'GET' && pathname === '/api/city/me'))
        return json(cityView());
      if (method === 'GET' && pathname === '/api/city/card')
        return json({ showCard: true, coins: cityView().state.coins, income: 118491, used: 45, capacity: 3560 });
    }
    if (scenarioId === 'eval-elev' && method === 'GET' && pathname === '/api/eval/DEMO42')
      return json(pupilEvaluation());
    if (scenarioId === 'eval-forgreninger' && method === 'GET' && pathname === '/api/teacher/eval/templates/sti42')
      return json(branchingTemplate());
    if (method === 'GET' && results?.has(pathname)) return json(results.get(pathname));
    if (scenarioId === 'olc-musik' && pathname === '/api/olc/control' && method === 'GET') {
      const settings = JSON.parse(fixtureResponse(url, method).body);
      settings.extras.audio = { screenId: fixtureId(971), enabled: true, volume: 20, streamUrl: null };
      return json(settings);
    }
    if (pathname === '/api/achievements/recent' && method === 'GET') {
      const ago = seconds => new Date(Date.parse(captureTime) - seconds * 1000).toISOString();
      return json({ now: captureTime, stories: scenarioId === 'nyhedsbjaelke' ? [
        { firstName: 'Alma', badgeId: 'playtest', rank: 3, awardedAtUtc: ago(11) },
        { firstName: 'Jonas', badgeId: null, rank: 0, awardedAtUtc: ago(38) },
        { firstName: 'Freja', badgeId: 'friday', rank: 1, awardedAtUtc: ago(82) },
        { firstName: 'Victor', badgeId: 'api', rank: 2, awardedAtUtc: ago(168) },
        { firstName: 'Aya', badgeId: null, rank: 0, awardedAtUtc: ago(231) }
      ] : [] });
    }
    if (scenarioId === 'olc-skaermadgang' && pathname === '/api/olc/dashboard') {
      if (method === 'POST' && body === JSON.stringify('demo')) {
        if (searchParams.get('temporary') !== 'true') return { status: 204 };
        temporaryDisplay = true;
        return json({ ticket: 'ZGVtbw==', expiresAt: new Date(Date.parse(stamp) + 86400000).toISOString() });
      }
      if (!temporaryDisplay) return json({}, 403);
    }
    if (method === 'GET' && dashboard?.has(pathname) && (scenarioId === 'elevoverblik' || searchParams.get('asUser') === U))
      return json(dashboard.get(pathname));
    if (['lectio-elevprofil', 'elevoverblik'].includes(scenarioId) && method === 'GET') {
      if (pathname === '/api/me') return json({ sub: U, name: student.name, roles: ['Student'], appRole: 'elev' });
      if (pathname === '/api/me/profile') return json({ displayName: student.name });
    }
    if (scenarioId === 'lectio-elevprofil' && method === 'GET') {
      if (pathname === '/api/lectio/me') return json({ lectio: null });
      if (pathname === '/api/lectio/me/lectio-candidates') return json({ authName: student.name, candidates: [] });
    }
    if (['lectio', 'lectio-linking'].includes(scenarioId) && pathname === '/api/lectio/me' && method === 'GET')
      return { ...json({ lectio: null }), headers: { 'X-LUP-Lectio-Site': 'https://teacher.example.test' } };
    if (scenarioId === 'project-deployments' && method === 'GET') {
      if (pathname === '/api/projects/deployments') return json(deploymentFixture());
      const history = pathname.match(/^\/api\/projects\/deployments\/services\/([^/]+)\/history$/);
      if (history) {
        const services = deploymentFixture().projects.flatMap(p => p.repositories.flatMap(r => r.services));
        const current = services.find(s => s.key === history[1]);
        return current ? json(current.recent) : json({}, 404);
      }
    }
    if (scenarioId === 'group-git-template' && method === 'GET') {
      const offer = `/api/github-classroom/holds/${H}/group-repositories`;
      const fullName = 'Mercantec-GHC/sensor-start';
      if (pathname === offer) return json({ version: 3, allowEmpty: true, paused: false, needsSetup: false,
        templates: [{ fullName, description: 'Et dashboard og en sensor, der sender målinger via MQTT.', files: [] }] });
      if (pathname === offer + '/preview' && searchParams.get('template') === fullName && searchParams.get('version') === '3')
        return json({ fullName, truncated: false, paths: [
          'dashboard/', 'dashboard/index.html', 'dashboard/style.css', 'docs/', 'docs/tilslutning.md',
          'sensor/', 'sensor/src/', 'sensor/src/main.cpp', 'sensor/platformio.ini', '.gitignore', 'README.md'
        ] });
    }
    const personal = scenarioId === 'project-quests';
    if (!personal && pathname === '/api/quest-rewards/me' && method === 'GET')
      return json({ userSub: U, gold: 325, xp: 1250, pending: [], claimedQuestIds: [] });
    if (personal && pathname === '/api/quests/holds') return json([{ id: H, name: workspace.name, canManage: false }]);
    if (personal && pathname.startsWith('/api/quest-rewards/')) {
      const reward = { questId: fixtureId(841), title: 'Giv projektet et billede', gold: 25, xp: 100, awardedAtUtc: FIXED_TIME };
      const overview = () => ({ userSub: U, gold: imageClaimed ? 350 : 325, xp: imageClaimed ? 1350 : 1250,
        pending: imageClaimed ? [] : [reward], claimedQuestIds: [fixtureId(840), ...(imageClaimed ? [reward.questId] : [])] });
      if (pathname === '/api/quest-rewards/me' && method === 'GET') return json(overview());
      if (pathname === '/api/quest-rewards/' + reward.questId + '/claim' && method === 'POST') {
        const claimed = !imageClaimed;
        imageClaimed = true;
        return json({ claimed, overview: overview() });
      }
    }
    if (personal && pathname === '/api/quests' && method === 'GET') {
      const task = (n, projectRequirement, title, description, daily = false) => ({
        id: fixtureId(n), holdId: H, title, description, projectRequirement, published: true,
        required: true, canManage: false, allowedGroupIds: [G], kind: daily ? 'daily' : 'main',
        occurrenceDate: daily ? today : null, submissionMode: daily ? 'individual' : 'group',
        rewardGold: daily ? 10 : 25, rewardXp: daily ? 20 : 100
      });
      return json([
        task(840, 'description', 'Præsentér jeres projekt', 'Forklar, hvem I bygger løsningen til.'),
        task(841, 'image', 'Giv projektet et billede', 'Vis, hvad I arbejder med.'),
        task(842, 'readme', 'Dokumentér projektet i README', 'Beskriv, hvordan andre kan installere og køre jeres løsning.'),
        task(843, 'video', 'Vis jeres projekt i en video', 'Optag en kort demo af projektet.'),
        task(844, 'logbook', 'Skriv i dagens logbog', 'Fortæl, hvad du har lavet, og hvad du vil arbejde videre med.', true)
      ]);
    }
    if (imagePreview && pathname === `/api/group-projects/${G}` && method === 'GET')
      return json({ ...project, coverId: null });
    if (studentProject && (pathname === `/api/group-projects/${G}` || (personal && pathname === '/api/group-projects')) && method === 'GET') {
      const goal = (n, projectRequirement, title, wordCount, projectMinWords, completed = false) => ({
        id: fixtureId(n), title, projectRequirement, wordCount, projectMinWords, completed,
        published: true, video: false, submissionId: completed ? fixtureId(n + 10) : null,
        revision: completed ? 1 : 0, approvedMembers: completed ? groups[0].members.map(m => m.id) : [], feedbackCount: 0
      });
      const card = { ...project, startsOn,
        canManage: false, canEdit: true, automationPaused: false, quests: [
        goal(840, 'description', 'Præsentér jeres projekt', personal ? 36 : 11, 30, personal),
        goal(841, 'image', 'Giv projektet et billede', null, null, true),
        goal(842, 'readme', 'Dokumentér projektet i README', 72, 100),
        goal(843, 'video', 'Vis jeres projekt i en video', null, null)
      ] };
      return json(pathname === '/api/group-projects' ? { projects: [card], canManage: false, ungrouped: [],
        automationPaused: false, settingsVersion: 1, missingProjects: 0 } : card);
    }
    if ((studentProject || scenarioId === 'project-notebook' || scenarioId === 'project-log-feedback') && pathname === `/api/group-projects/${G}/logbook` && method === 'GET') {
      const authors = groups[0].members.map(({ id, displayName }, index) => ({
        id, name: displayName, isMe: studentProject && index === 0, former: false, writtenToday: true, completedToday: true
      }));
      const memberId = searchParams.get('memberId') || authors[0].id;
      const member = authors.find(item => item.id === memberId);
      if (!member) return json({}, 404);
      const date = searchParams.get('date') || today;
      const writtenDays = ['2026-11-02', '2026-11-03', '2026-11-05', '2026-11-06', today];
      const written = writtenDays.includes(date);
      const text = date !== today ? 'Jeg har testet, om sensoren sender en måling hvert minut.'
        : member === authors[0] ? 'Jeg fik temperaturmålingerne fra sensoren ind i vores dashboard.\n\nJeg opdagede, at grafen viste den samme måling to gange, når forbindelsen røg. I morgen tester jeg det sammen med Emil.'
          : 'Jeg tilføjede luftfugtighed til vores dashboard og markerede de perioder, hvor sensoren var offline.';
      return json({ projectId: G, today, startsOn: studentProject ? startsOn : project.startsOn, endsOn: project.endsOn,
        automationPaused: false, members: authors, memberId, date, canWrite: member.isMe && date >= startsOn && date <= today,
        text: written ? text : '', version: written ? 1 : 0, updatedAtUtc: written ? date + 'T08:42:00Z' : null,
        canGiveFeedback: !studentProject && written,
        feedbackDays: !studentProject || member.isMe ? [today] : [],
        feedback: date === today && (!studentProject || member.isMe) ? [{ teacherName: 'Sofie Dahl',
          createdAtUtc: today + 'T10:00:00Z', text: 'Flot fejlfinding. Hvad sker der, hvis sensoren mister forbindelsen igen?', entryVersion: 1 }] : [],
        writtenDays, completedDays: writtenDays, completedToday: true, rewardXp: 20, rewardGold: 10 });
    }
    if (studentProject && pathname === `/api/notebooks/projects/${G}` && method === 'GET')
      return json({ notebookId: fixtureId(509), projectId: G, holdId: H, projectTitle: project.title,
        canEdit: true, canComment: true, archived: false,
        pages: projectPages.map(item => ({ ...item, isMyPage: item.membershipId === groups[0].members[0].id })) });
    if (imagePreview && pathname === `/api/projects/group/${G}/cover-preview` && method === 'POST')
      return { status: 200, contentType: 'image/webp', headers: { 'X-LUP-Project-GitHub': 'readme' },
        staticPath: characterArtwork[1].staticPath };
    if (imagePreview && pathname === `/api/projects/group/${G}/media` && method === 'GET')
      return json({ canUpload: false, canUploadImage: true, canUploadVideo: true, rules: [], uploads: [], versions: [], automationPaused: false });
    if (pathname === `/api/projects/hold/${H}/automatic-quests` && method === 'GET')
      return json({ options: { readme: true, readmeWords: 100, image: true, video: true, description: true },
        version: 1, customVideo: true });
    if (scenarioId === 'hold-project-names' && pathname === '/api/forloeb/guide' && method === 'GET') {
      return json({ ...guideOptions, draft: { step: 4, draftVersion: 1, requestId: fixtureId(519), name: project.holdName,
        courseTitle: course.title, subjectName: project.subjects[0], allowEmpty: true, groupMode: 'random', groupSet: sets[0].name,
        pupils: groups.flatMap(g => g.members.map(m => ({ name: m.displayName, userSub: m.userSub, group: g.name }))) } });
    }
    if (method === 'POST' && pathname === `/api/badges/awards/${fixtureId(895)}/open`) {
      const firstOpen = !awardOpened;
      awardOpened = true;
      return json(firstOpen);
    }
    if (pathname === '/api/easter-hunt' && method === 'GET') return json(easterSummary());
    if (pathname === '/api/easter-hunt/encounter' && method === 'POST') return json({
      egg: eggCollected ? null : { id: eggId, rarity: 'epic', name: 'Episk æg', points: 8, expiresAt: '2026-11-09T09:10:00Z' },
      retryAt: '2026-11-09T09:02:00Z' });
    if (pathname === `/api/easter-hunt/encounters/${eggId}/claim` && method === 'POST') {
      const alreadyCollected = eggCollected; eggCollected = true;
      return json({ encounterId: eggId, rarity: 'epic', points: 8, alreadyCollected, summary: easterSummary() });
    }
    return await cake(url, method, body) ?? await arcade(url, method, body) ?? fixtureResponse(url, method);
  };
}

/** Returns a local response, never a URL to an API. Unknown endpoints fail closed. */
export function fixtureResponse(urlLike, method = 'GET') {
  const url = new URL(urlLike, 'http://fixture.invalid');
  const p = url.pathname.replace(/^\/api\/?/, '');
  if (method === 'GET' && p === 'teacher/eval/templates') return json(evaluationTemplates());
  if (method === 'GET' && (p === 'teacher/eval/templates/afslutning' || p === 'teacher/eval/evaluations/byg42')) {
    const project = evaluationTemplates().find(item => item.id === 'afslutning');
    return json(p === 'teacher/eval/evaluations/byg42' ? evaluationDraft(project) : project);
  }
  if (method === 'GET' && p === 'teacher/eval/evaluations') return json([
    { id: 'netvaerk', title: 'Netværk i praksis', classLabel: 'H3', code: 'KABEL7', status: 'OPEN',
      createdAt: '2026-12-10', updatedAt: '2026-12-10', _count: { questions: 8, responses: 14 } },
    { id: 'midtvejs', title: 'Midtvejsevaluering', classLabel: 'GF2', code: 'BYTE42', status: 'DRAFT',
      createdAt: '2026-12-08', updatedAt: '2026-12-08', _count: { questions: 6, responses: 0 } },
    { id: 'databaser', title: 'Fra måling til database', classLabel: 'H3', code: 'DATA93', status: 'CLOSED',
      createdAt: '2026-12-01', updatedAt: '2026-12-01', _count: { questions: 10, responses: 21 } },
  ]);
  if (p === 'slides') return json(slideCatalog);
  if (slideCovers.has(p))
    return { status: 200, contentType: 'image/webp', body: readFileSync(slideCovers.get(p)) };
  if (p === 'olc/control/screens' || p === 'olc/dashboard/heartbeat') {
    const screen = { id: fixtureId(971), name: 'Infoskærm ved tavlen', width: 1280, height: 720,
      theme: 'christmas', revision: 1, online: true, lastSeen: stamp };
    if (p === 'olc/dashboard/heartbeat' && method === 'POST') return json(screen);
    if (p === 'olc/control/screens' && method === 'GET') return json([screen, {
      ...screen, id: fixtureId(972), name: 'Skærm i fællesområdet', theme: 'arcade', online: false,
      lastSeen: new Date(Date.parse(stamp) - 1200000).toISOString()
    }]);
  }
  if (method !== 'GET' && method !== 'HEAD') {
    if (method === 'POST' && p === 'notebooks/mine') return json({ id: N, ownerSub: T, ownerName: 'Underviser QA', canEdit: true, canShare: true });
    if (method === 'POST' && p === 'references/graph') {
      const entities = [
        { reference: { kind: 'notebook-page', id: notebookPages[0].id }, title: notebookPages[0].title, href: `/notebook/${notebookPages[0].id}`, contextLabel: 'Notesbog' },
        { reference: { kind: 'notebook-page', id: notebookPages[1].id }, title: notebookPages[1].title, href: `/notebook/${notebookPages[1].id}`, contextLabel: 'Notesbog' },
        { reference: { kind: 'notion-page', id: P }, title: page.title, href: `/notion/${P}`, contextLabel: workspace.name, holdId: H }
      ];
      const nodes = entities.map(entity => ({ key: `${entity.reference.kind}:${entity.reference.id}`, entity }));
      return json({ nodes, edges: [{ fromKey: nodes[0].key, toKey: nodes[1].key }, { fromKey: nodes[1].key, toKey: nodes[2].key }], total: nodes.length, hasMore: false });
    }
    if (['notebooks/profile', 'gifts/profile', 'me/actions/read'].includes(p)) return json({});
    if (p === 'lectio/auth-links/resolve') return json({ links: [{ lectioId: student.lectioId, authSub: U }] });
    return json({ error: 'capture_fixture_mutation_blocked' }, 404);
  }
  const quote = { day: stamp.slice(0, 10), text: 'Al læring begynder med sund nysgerrighed og med at blive ved med at stille spørgsmål.', source: 'Mahatma Gandhi' };
  if (p === 'daily-quotes' && method === 'GET') {
    const proposal = { createdAt: stamp, day: null, source: null, dismissed: false, mine: false };
    const referenceUrl = 'https://www.mkgandhi.org/voiceoftruth/basiceducation.php';
    const automaticId = fixtureId(980);
    return json({ today: quote.day, canChoose: true, current: quote, automatic: true, automaticId, referenceUrl, entries: [
      { ...proposal, id: fixtureId(983), submittedBy: 'Ida', text: 'Spørg sidemakkeren, hvad de har lært i dag.' },
      { ...proposal, id: fixtureId(982), submittedBy: 'Milo', text: 'Et lille skridt tæller også, når du går i den rigtige retning.' },
      { ...proposal, id: fixtureId(981), submittedBy: 'Alma', text: 'Prøv at forklare koden højt. Måske hører du selv løsningen.' },
      { ...proposal, id: automaticId, inPool: true, referenceUrl, text: quote.text, source: quote.source },
      { ...proposal, id: fixtureId(984), inPool: true, text: 'Man lærer at programmere ved at skrive programmer.',
        source: 'Bjarne Stroustrup', referenceUrl: 'https://stroustrup.com/programming_preface.pdf#page=3' },
      { ...proposal, id: fixtureId(985), inPool: true, text: 'Den fejl, du finder i dag, kan du hjælpe en anden med i morgen.', source: 'Kodeværkstedet' },
      { ...proposal, id: fixtureId(986), inPool: false, text: 'Prøv én ting ad gangen, så ved du, hvad der virker.', source: 'Robotværkstedet' }
    ] });
  }
  if (p === 'olc/control' || p === 'olc/dashboard/settings') {
    return json({
      quote: p === 'olc/dashboard/settings' ? quote : null,
      theme: 'christmas', showSchedule: true, showTeachers: true, showDeployments: true,
      message: ':vatson: Byt roller, når tiden er gået 👋',
      messageUntil: null, pageSeconds: 15, revision: 1,
      layout: null, deploymentCount: 3, showCommitMessages: true, scheduleCount: 6,
      extras: {
        showNext: true, showQr: true, showTimer: true, showTip: true, showQuote: true,
        qrTitle: 'Åbn materialet', qrUrl: 'https://lup.dk/library',
        timerTitle: 'Parprogrammering', timerMinutes: 20,
        timerEnd: new Date(Date.parse(stamp) + 1155000).toISOString()
      }
    });
  }
  if (p === 'olc/dashboard') {
    const at = minutes => new Date(Date.parse(stamp) + minutes * 60_000).toISOString();
    const source = data => ({ data, updatedAt: stamp, stale: false });
    const lesson = (title, start, end, kind = 'teaching', attendanceMode = 'physical') =>
      ({ title, start: at(start), end: at(end), kind, attendanceMode });
    const group = (name, current, next, ...rest) => ({ name, current, next, lessons: [current, next, ...rest] });
    return json({
      now: stamp,
      schedule: source({ date: stamp.slice(0, 10), classes: [
        group('GF2', lesson('Programmering', -30, 15), lesson('Databaser', 30, 75),
          lesson('Byg en webshop', 120, 195, 'workshop'), lesson('Fælles opsamling', 210, 230, 'other', 'online')),
        group('H1', lesson('SQL', -15, 60), lesson('Projektarbejde', 75, 120, 'workshop')),
        group('H2', lesson('Webdesign', -60, 90), lesson('Vejledning', 135, 180, 'other', 'online')),
        group('H3', lesson('Netværk', -10, 90), lesson('Praktisk prøve', 180, 270, 'exam'))
      ] }),
      kasper: source({ name: 'Tobias', avatarId: 'raymond', status: 'I huset', returnsAt: null }),
      mathias: source({ name: 'Alma', avatarId: 'bip01', status: 'Eksternt', returnsAt: null }),
      deployments: source([
        { service: 'Atlas', title: 'Vis sensorernes batteriniveau', status: 'running', createdAt: at(-2), startedAt: at(-2), finishedAt: null },
        { service: 'Nova', title: 'Tilføj øvelser med JOIN', status: 'done', createdAt: at(-21), startedAt: at(-21), finishedAt: at(-18) },
        { service: 'Pixel', title: 'Vis nye kalenderaftaler', status: 'done', createdAt: at(-49), startedAt: at(-49), finishedAt: at(-44) }
      ])
    });
  }
  if (p === 'me') return json({ sub: T, name: 'Underviser QA', email: 'underviser@example.test', roles: ['Teacher'] });
  if (p === 'me/profile') return json({ displayName: 'Underviser QA' });
  if (p === 'me/onboarding') return json(url.searchParams.get('preview') === 'teacher' ? [
    { stop: 'welcome', title: 'Velkommen til LUP', text: 'Hej! Jeg er LUPP. Mine venner og jeg viser dig, hvor du opretter hold, deler noter og følger op på afleveringer.' },
    { stop: 'courses', title: 'Mine hold', text: 'Vælg »Nyt hold« for at komme i gang. Har du allerede et hold? Brug genvejen »Forløb« på holdet til at åbne undervisningen.' },
    { stop: 'notes', title: 'Notesbøger', text: 'Jeg samler teorien ét sted. Vælg »Ny notesbog« for at skrive og udgive sider, eller åbn »Elevnotesbøger« for at læse elevernes noter.' },
    { stop: 'notifications', title: 'Notifikationer', text: 'Mangler en aflevering feedback? Tryk på klokken, og vælg »Se alle notifikationer«. Her kan du gå direkte til elevens arbejde.' },
    { stop: 'tools', title: 'Underviserværktøjer', text: 'Skal klassen også med på tur? Åbn »Underviserværktøjer« i avatarmenuen, og vælg »Se onboarding for elever«.' }
  ] : []);
  if (p === 'me/samspil') return json({ subject: T, result: { code: 'ISTP', length: 60, createdAt: stamp } });
  if (p === 'me/cv') return json({
    subject: T, version: fixtureId(941),
    draft: { name: 'Anna Nielsen', contact: 'Viborg · anna@example.test',
      summary: 'Jeg søger en læreplads som datatekniker med speciale i programmering. Jeg arbejder med C#, SQL og webudvikling.',
      experience: 'Frivillig i den lokale kodeklub', excluded: [], contributions: {}, samspil: null },
    work: [{ id: 'klima', title: 'Indeklima i klasselokalet', detail: 'Gruppeprojekt med MQTT og C#' }], badges: [],
    education: { asOf: '2026-12-14', items: [{ id: 'fag', title: 'Programmering og databaser', detail: 'Mercantec, Viborg' }] }
  });
  if (p === 'me/favorite-shortcuts') return json({ revision: fixtureId(940), items: [] });
  if (p === 'games/progress/overview') return json({ date: '2026-11-09', games: [], nextRoundAt: '2026-11-10T00:00:00Z' });
  if (p === 'me/avatars') return json(avatarProfile);
  if (p === 'ctf-status') return json(true);
  if (p === 'ctf/me') return json({ alias: 'Nordlys', hidden: false, isTeacher: true, isManager: false,
    points: 825, solved: 5, trainingCount: 12, holds: [{ id: H, name: 'H3' }], results: [] });
  if (p === 'ctf/events') return json({ nowUtc: FIXED_TIME, hasAlias: true,
    events: ['Kodejagten', 'Vinterturneringen'].map((title, i) => ({
      id: fixtureId(500 + i), title, description: '', teamMode: !i, formation: 'self', minTeamSize: 2, maxTeamSize: 4,
      startsAtUtc: i ? '2026-11-18T08:00:00Z' : '2026-11-09T08:00:00Z',
      endsAtUtc: i ? '2026-11-18T14:00:00Z' : '2026-11-09T14:00:00Z', version: 1, canManage: false,
      registered: !i, ready: !i, myTeamId: i ? null : G, myTeamName: i ? null : 'Team Nord',
      memberCount: 18, teamCount: i ? 0 : 6, challengeCount: i ? 8 : 10
    })) });
  if (p === 'me/home-game') return json(homeGame.homeGameFixture());
  if (p === 'city/card') return json({ showCard: false });
  if (p === 'badges/mine') return json({ holds: [], entries: [{
    id: fixtureId(895), badgeId: 'playtest', rank: 2, status: 'earned', updatedUtc: stamp,
    evidence: 'Du testede prototypen med tre spillere og brugte deres observationer til at forbedre styringen.',
    sharedName: 'Alex'
  }] });
  if (p === 'me/actions') return json({ generatedAtUtc: stamp, items: actionItems });
  if (p === 'me/actions/read') return json({});
  if (p === 'gifts' || p === 'gifts/inbox') return json({ received: [], sent: [], unopenedCount: 0 });
  if (p === 'gifts/recipients') return json([]);
  if (p === 'gifts/profile' || p === 'notebooks/profile') return json({});
  if (p === 'me/memberships') return json([{ forloebId: W, forloebName: workspace.name, holdId: H, holdName: workspace.name, role: 'Elev' }]);
  if (p === 'holds/mine') return json([{ holdId: H, forloebId: W, holdName: workspace.name,
    forloebName: workspace.name, description: workspace.description, createdAtUtc: stamp,
    memberCount: members.length, unlinkedMemberCount: 0, lectioSources: [], canManage: true,
    isFavorite: false, templateSlug: 'h3', archived: false }]);
  if (p === 'forloeb/guide') return json(guideOptions);
  if (p.startsWith('forloeb/guide/plan/')) return json({ subjects: project.subjects, goals: [course.learningObjectives], quests: [] });
  if (p === 'forloeb') return json([{ id: W, name: workspace.name, description: course.description }]);
  if (p === `hold-workspace/${W}` || p === `hold-workspace/holds/${H}`) return json(workspace);
  if (p === `knowledge-checks/live/holds/${H}`) return json([{ code: '435812', title: 'Hvilket programmeringssprog er dette?', isHost: true }]);
  if (p === 'quests/holds') return json([{ id: H, name: workspace.name, canManage: true }]);
  if (p === 'quests/members') return json(members);
  if (p === 'quests') return json(quests);
  if (p.startsWith('quests/')) return json(quests.find(quest => quest.id === p.split('/')[1]) ?? {}, quests.some(quest => quest.id === p.split('/')[1]) ? 200 : 404);
  if (p === 'groups') return json(groups);
  if (p === 'materials') return json(materials);
  if (p === 'submissions') return json([submission]);
  if (p === `submissions/${S}`) return json(submission);
  if (p === `holds/${H}/submission-overview`) return json(overview);
  if (p === `holds/${H}/calendar`) return json(calendar);
  if (p === `holds/${H}/teaching-courses`) return json({ holdId: H, canManage: true, courses: [course] });
  if (p === `holds/${H}/teaching-courses/catalog`) return json(resources);
  if (p === `holds/${H}/group-sets`) return json(sets);
  if (p === 'notion/collections') return json([{ id: P, rootPageId: P, title: page.title,
    holdId: H, holdName: workspace.name, updatedAtUtc: stamp, isStandaloneRoot: true }]);
  if (p === 'notion/holds') return json([{ id: H, name: workspace.name, canManage: true }]);
  if (p === `notion/holds/${H}/members`) return json(members);
  if (p === `notion/holds/${H}/groups`) return json(groups);
  if (p === 'notion/pages') return json([page]);
  if (p === 'references/backlinks') return json([]);
  if (p === `notion/pages/${P}/context` || p === `notion/pages/${P}/published-context`) return json({ pageId: P,
    holdId: H, title: page.title, canEdit: false, members, polls: [], pages: [page], updatedAtUtc: stamp,
    publishedAtUtc: page.publishedAtUtc, publishedStateBase64: documentSnapshot, drawings: [] });
  if (p === `notion/holds/${H}/graph` || p === `notion/graph/${P}`) return json({ holdId: H, collectionId: P,
    title: workspace.name, canRename: true, wholeHold: true, nodes: [{ id: P, title: course.title }, { id: fixtureId(79), title: 'MQTT og sensordata' },
      { id: fixtureId(80), title: 'Datamodellen' }], edges: [{ fromId: P, toId: fixtureId(79) }, { fromId: P, toId: fixtureId(80) }] });
  if (p === 'projects/catalog') return json(url.searchParams.get('publicOnly') === 'true' ? publicCatalog : projectCatalog);
  if (p === 'group-projects') return json({ projects: projectBoard, canManage: true, ungrouped: [],
    automationPaused: false, settingsVersion: 1, missingProjects: 0 });
  const selectedProject = projectBoard.find(item => p === `group-projects/${item.id}`);
  if (selectedProject) return json(selectedProject);
  if (catalogCovers.has(p)) return json(catalogCovers.get(p));
  if (p === `projects/group/${fixtureId(80)}/media`) return json({ canUpload: false, rules: [], uploads: [], versions: [] });
  if (p === `projects/group/${G}/media`) return json({ canUpload: false, rules: [], uploads: [],
    versions: [{ fileAssetId: project.coverId, kind: 'image', title: 'Klima i klasselokalet', version: 1,
      uploader: project.members[0], receivedAtUtc: stamp, participants: [], comments: [] }] });
  if (p === `github-classroom/projects/${G}`) return json({ status: 'ready', fullName: projectRepo, isPublic: true,
    url: `https://github.com/${projectRepo}`, defaultBranch: 'main', template: null,
    allowEmpty: true, templates: [], version: 3, canEdit: true, canRenameRepository: true,
    members: project.members.map(name => ({ name, status: 'active', isMe: false })) });
  if (p === `github-classroom/projects/${G}/files`) {
    const path = url.searchParams.get('path') ?? '';
    const entries = projectEntries(path);
    if (entries.length) return json({ branch: 'main', path, entries, truncated: false });
  }
  if (p === `github-classroom/projects/${G}/file`) {
    const path = url.searchParams.get('path');
    if (projectFiles.has(path)) return json({ branch: 'main', path, text: projectFiles.get(path) });
  }
  if (p === `github-classroom/projects/${G}/readme`) return json({ status: 'synced', branch: 'main',
    sha: 'a'.repeat(40), author: project.members[0], changedUtc: stamp, checkedUtc: stamp, text: projectReadme });
  if (p === `notebooks/projects/${G}`) return json({ notebookId: fixtureId(509), projectId: G, holdId: H,
    projectTitle: project.title, canEdit: true, canComment: true, archived: false, pages: projectPages });
  if (p === `notebooks/${fixtureId(509)}/pages`) return json({ items: projectNotes, total: projectNotes.length });
  const projectNote = projectNotes.find(note => p.startsWith(`notebooks/pages/${note.id}/`));
  if (projectNote && p.endsWith('/context')) return json({ ...projectNote, documentId: projectNote.id,
    projectId: G, canRead: true, canEdit: true, canComment: true, canShare: false, pages: projectNotes,
    stateBase64: url.searchParams.has('knownRevision') ? null : documentSnapshot });
  if (projectNote && p.endsWith('/project-history')) return json([{ revision: projectNote.revision,
    savedAtUtc: projectNote.updatedAtUtc, contributors: [projectNote.lastEditedByName] }]);
  if (projectNote && p.endsWith(`/project-history/${projectNote.revision}`))
    return json({ revision: projectNote.revision, text: 'Forbind sensoren, send målingen med MQTT, og forklar hvordan data ender i dit dashboard.' });
  if (p === 'notebooks/today') return json('2026-11-09');
  if (p === 'notebooks/templates') return json(templates);
  if (p === 'notebooks/mine') return json({ id: N, ownerSub: T, ownerName: 'Underviser QA', canEdit: true, canShare: true });
  if (p === 'notebooks/shared') return json([]);
  if (p === 'notebooks/teacher') return json(members.slice(0, 4).map((member, index) => ({ id: fixtureId(400 + index), ownerSub: member.userSub,
    ownerName: member.displayName, holds: [workspace.name], latestJournalDate: '2026-11-09', updatedAtUtc: stamp })));
  if (p === `notebooks/${N}/pages`) return json({ items: notebookPages, total: notebookPages.length });
  if (p === `notebooks/${N}/shares`) return json([]);
  if (p.includes('notebooks') && p.endsWith('/graph')) return json({ notebookId: N, nodes: notebookPages,
    total: notebookPages.length, edges: [{ fromId: notebookPages[0].id, toId: notebookPages[1].id }] });
  if (p.startsWith('notebooks/pages/') && p.endsWith('/context')) return json({ documentId: p.split('/')[2], pageId: p.split('/')[2], notebookId: N,
    title: notebookPages.find(entry => entry.id === p.split('/')[2])?.title ?? course.title, kind: 'note', canRead: true, canEdit: false,
    canComment: true, canShare: false, stateBase64: documentSnapshot, updatedAtUtc: stamp, revision: 1, parentPageId: null, pages: notebookPages, tags: ['iot'], drawings: [] });
  if (p.startsWith('notebooks/pages/') && (p.endsWith('/comments') || p.endsWith('/backlinks'))) return json([]);
  if (p === 'lectio/me') return json({ lectio: { lectioId: student.lectioId } });
  if (p === 'lectio/me/student') return json(student);
  if (p === 'lectio/programmeringselever') return json({ students: [student, { ...student, lectioId: 'qa-emil', name: 'Emil Hansen', vuf: { earned: 8, required: 10, ok: false } }] });
  if (p === 'lectio/auth-links/resolve') return json({ links: [{ lectioId: student.lectioId, authSub: U }] });
  if (p.startsWith('lectio/students/') && p.endsWith('/studieplan')) return json(plan);
  if (p === 'users') return json([{ id: U, sub: U, displayName: 'Anna Nielsen', name: 'Anna Nielsen', email: 'anna@example.test', appRole: 'elev', roles: ['Elev'] }]);
  if (p === 'lectio/holds/tracked' || p === 'lectio/holds/saved') return json({ summary: { holdCount: 1, memberCount: 6, uniqueStudents: 6 },
    holds: [{ id: 'qa-h3', lectioHoldKey: 'H3-2026', name: workspace.name, year: '2026', yearLabel: '2026/2027', memberCount: 6,
      startDate: '2026-11-02', endDate: '2026-12-11', dateSource: 'Lectio', isTracked: true }] });
  if (p === 'lectio/hold' || p === 'lectio/holds') return json({ holds: [] });
  if (p === 'calendar/holds') return json({
    holds: [{ holdId: H, forloebId: W, name: workspace.name, canManage: !url.searchParams.has('asUser') }],
    events: calendar.map(entry => ({ ...entry, attendanceMode: 'physical' })),
    deadlines: quests.filter(quest => quest.deadlineUtc).map(quest => ({
      questId: quest.id, holdId: H, title: quest.title, deadlineUtc: quest.deadlineUtc })),
    questChoices: url.searchParams.has('asUser') ? [] : quests.map(quest => ({ questId: quest.id, holdId: H, title: quest.title }))
  });
  if (p === 'calendar/mine') return json({ azureUpn: 'underviser@example.test', fromUtc: url.searchParams.get('from'), toUtc: url.searchParams.get('to'), configured: true,
    events: [{ id: 'fixture-outlook-meeting', subject: 'Møde med fagteamet', start: '2026-11-09T08:30:00Z', end: '2026-11-09T09:15:00Z',
      isAllDay: false, location: 'Mødelokale 2', isOnlineMeeting: false, isPrivate: false, isCancelled: false, showAs: 'busy' }] });
  if (p === 'olc/dashboard/message-emojis') return json([{ id: fixtureId(500), name: 'vatson',
    contentUrl: '/images/characters/vatson/vatson.webp', altText: 'Vatson – testemoji' }]);
  if (p === 'emojis') return json([{ id: fixtureId(500), name: 'vatson', contentType: 'image/webp', sizeBytes: 1000, updatedAtUtc: stamp,
    contentUrl: '/images/characters/vatson/vatson.webp', category: 'people', keywords: ['lup'], altText: 'Vatson – testemoji' }]);
  if (p === `knowledge-checks/publications/${fixtureId(767)}`) return json({
    id: fixtureId(767), title: 'Temperaturerne i Knuds iglo', topic: 'Linux, filer og tjenester',
    description: 'Brug Linux-kommandoer, fortolk rettigheder og find årsagen til en manglende temperaturmåling.',
    characterHost: { slug: 'knud', difficulty: 'Begynder',
      intro: 'Der er målt 99 °C under isen. NOOT NOOT! Hjælp mig med at læse filen, undersøge adgangen og få en ny måling fra igloens prøvetjeneste.' },
    estimatedMinutes: 6, questionCount: 6, feedbackMode: 'after-submit', holdId: null, maxAttempts: null,
    isActive: true, activeAttemptId: fixtureId(768), latestAttemptId: fixtureId(768), attemptsUsed: 1
  });
  if (p === `knowledge-checks/publications/${fixtureId(767)}/attempts/${fixtureId(768)}`) {
    const prompts = [
      ['Knud åbner en terminal på Ubuntu Server. Hvordan kommer han tilbage til sin hjemmemappe og ser hele stien?',
        ['ls -a', 'cd "$HOME" og derefter pwd', 'cd / og derefter whoami', 'pwd og derefter ls -l']],
      ['Knud står i mappen med temperatur.csv. Filen er lang, og nye målinger tilføjes nederst. Hvilken kommando viser kun den seneste måling?',
        ['wc -l temperatur.csv', 'head -n 1 temperatur.csv', 'ls -l temperatur.csv', 'tail -n 1 temperatur.csv']],
      ['Linjerne har formen 2026-01-08T09:14:00Z,99. Hvad tæller grep \',99$\' temperatur.csv | wc -l?',
        ['Linjer, der slutter med præcis ,99', 'Alle temperaturer på mindst 99 °C', 'Alle forekomster af 99 i tidsstemplerne', 'Antallet af forskellige temperaturer']],
      ['Mappen iglo tilhører Knud og har rettighederne drwx------. Filen inde i mappen kan læses af alle. Hvorfor kan eleven Lea som almindelig bruger alligevel ikke åbne den?',
        ['Lea mangler skriveret til selve filen.', 'Filen skal have ret til at blive kørt som program.', 'Lea mangler x på mappen og kan derfor ikke følge stien.', 'Kun den bruger, der oprettede filen, kan læse en CSV-fil.']],
      ['Brugertjenesten knud-temperatur.service er stoppet. Loggen siger »cannot open ./maal.sh: No such file«. Hvad undersøger du først?',
        ['Om målefilen har mindst fire linjer', 'Om tjenestens arbejdsmappe indeholder filen maal.sh med det rigtige navn', 'Om maskinen bruger Ubuntu eller Debian', 'Om temperaturen er over 99 °C']],
      ['Prøvetjenesten skriver én simuleret måling ved hver start. Hvordan viser Knud bedst, at genstarten virkede?',
        ['Han ser, at der står en gammel måling på 22 °C.', 'Han ser, at mappen iglo stadig findes.', 'Han kontrollerer, at filen har det samme navn som før.', 'Han sammenligner linjetallet før og efter og tjekker det nye UTC-tidsstempel og værdien.']]
    ];
    return json({
      id: fixtureId(768), status: 'started', questionIndex: 0, revision: 1, results: null, score: null,
      checkedResults: [], answers: [], questions: prompts.map(([prompt, options], index) => ({
        id: `22cbaaf3-508a-4737-ab8e-787f890b234${index + 1}`, kind: 'single', prompt, options
      }))
    });
  }
  if (p === 'knowledge-checks/live/435812') {
    const players = ['Alma', 'Noah', 'Karla', 'Viggo', 'Asta', 'Mikkel', 'Otto', 'Freja']
      .map((nickname, i) => ({ id: fixtureId(750 + i), nickname }));
    return json({
      code: '435812', title: 'Hvilket programmeringssprog er dette?', phase: 'lobby',
      questionIndex: -1, questionCount: 10, questionSeconds: 30, serverNowUtc: stamp, deadlineUtc: null,
      locked: false, isHost: true, playerCount: players.length, answeredCount: 0, players, standings: [],
      question: null, reveal: null, personal: null, recap: null, extraSeconds: 0, speedBonus: false
    });
  }
  if (p === `knowledge-checks/publications/${fixtureId(710)}/attempts/${fixtureId(730)}`) {
    const rows = [
      ['Hvilket JOIN bevarer alle kunder, også dem uden ordrer?', ['INNER JOIN', 'LEFT JOIN', 'CROSS JOIN'], 1, 0,
        'Med kunder til venstre bevarer LEFT JOIN hver kunde. For en kunde uden ordrer står der NULL i ordrekolonnerne.'],
      ['Hvordan finder du de kunder, der mangler en ordre?', ['WHERE o.id IS NULL', 'WHERE o.id = NULL'], 0, 0,
        'Brug IS NULL til at teste, om der mangler en værdi.'],
      ['Hvilken kolonne kobler typisk en ordre til en kunde?', ['beløb', 'kunde_id'], 1, 1,
        'Fremmednøglen kunde_id henviser til kundens id.'],
      ['Hvad tæller COUNT(o.id)?', ['Alle rækker', 'Ordre-id’er med en værdi'], 1, 0,
        'COUNT ser bort fra NULL i den valgte kolonne.'],
      ['En kunde har tre ordrer. Hvor mange rækker giver et JOIN på kunden?', ['Én', 'Tre'], 1, 1,
        'Hver ordre giver en matchende række.'],
      ['Hvordan grupperer du rækker efter kunde?', ['GROUP BY k.id', 'ORDER BY k.id'], 0, 0,
        'GROUP BY samler rækker med samme kunde-id.']
    ];
    const questions = rows.map(([prompt, options], i) => ({ id: fixtureId(740 + i), prompt, options, kind: 'single' }));
    return json({ id: fixtureId(730), status: 'graded', revision: 3, questionIndex: 5, score: 4, questions,
      answers: rows.map(([, , , selected], i) => ({ questionId: questions[i].id, selectedOptions: [selected], text: null })),
      results: rows.map(([, , correct, selected, explanation], i) => ({
        questionId: questions[i].id, correct: correct === selected, correctOptions: [correct], acceptedAnswers: [], explanation
      })) });
  }
  if (p === 'knowledge-checks' || p === `knowledge-checks/publications/${fixtureId(710)}`) {
    const publications = [
      ['Find den manglende række', 'SQL', 'raymond', 'Brug et JOIN til at finde kunder uden ordrer.', 8],
      ['Fra alarm til stabil drift', 'Monitorering', 'uptimedaddy', 'Undersøg, hvorfor en tjeneste er holdt op med at svare.', 6],
      ['Fra idé til gameplay loop', 'Game Design', 'lupp', 'Hvordan ved spilleren, at en handling lykkedes?', 7]
    ].map(([title, topic, slug, description, estimatedMinutes], i) => ({
      id: fixtureId(710 + i), quizId: fixtureId(720 + i), title, topic, description, estimatedMinutes,
      questionCount: 6, isActive: true, isCurrentPractice: true, holdId: null, feedbackMode: 'after-submit',
      createdAtUtc: stamp, characterHost: { slug, difficulty: 'Begynder', intro: '' }, attemptsUsed: i < 2 ? 1 : 0,
      latestAttemptId: i < 2 ? fixtureId(730 + i) : null, activeAttemptId: i === 1 ? fixtureId(731) : null
    }));
    if (p !== 'knowledge-checks') return json(publications[0]);
    return json({ owned: [], holds: [], publications, history: publications.slice(0, 2).map((quiz, i) => ({
      publicationId: quiz.id, attemptId: quiz.latestAttemptId, title: quiz.title, questionCount: quiz.questionCount,
      status: i ? 'started' : 'graded', score: i ? null : 4, startedAtUtc: stamp, submittedAtUtc: i ? null : stamp, canOpen: true
    })) });
  }
  if (p === 'knowledge-checks/characters/knud') return json([{
    id: '497ea558-c27f-4e8d-a76d-c7b076116638', title: 'Temperaturerne i Knuds iglo', topic: 'Linux, filer og tjenester',
    questionCount: 6, estimatedMinutes: 6, difficulty: 'Begynder'
  }]);
  if (p === 'knowledge-checks/characters/uptimedaddy') return json([{
    id: 'ac378b90-9da2-4ecc-aaef-96d2b03d8273', title: 'Fra alarm til stabil drift', topic: 'Monitorering og logning',
    questionCount: 6, estimatedMinutes: 6, difficulty: 'Begynder'
  }]);
  if (p === 'character-artwork') {
    const slug = url.searchParams.get('characterSlug');
    const offset = Number(url.searchParams.get('offset') || 0);
    const items = characterArtwork.map(entry => entry.item).filter(item => !slug || item.characterSlug === slug).slice(offset);
    return json({ items, nextOffset: null });
  }
  if (p.startsWith('character-artwork/') && p.endsWith('/content')) {
    const entry = characterArtwork.find(({ item }) => item.imageUrl === url.pathname);
    if (entry) return { status: 200, contentType: 'image/webp', staticPath: entry.staticPath };
  }
  if (p === 'platform-updates') return json([{ id: 'fixture-update', date: '2026-11-09', title: 'Eksempel på en visuel opdatering',
    description: 'Denne fiktive post viser ændringsoversigtens layout.', after: { id: 'fixture-vatson', alt: 'Vatson som testbillede' }, before: null },
    ...Array.from({ length: 11 }, (_, i) => ({ id: `fixture-update-${i}`, date: `2026-10-${20 - i}`,
      title: 'Eksempel på et tidligere opslag', description: 'Et fiktivt opslag til at afprøve indlæsningen af flere opdateringer.' }))]);
  if (p === 'platform-updates/images/fixture-vatson') return { status: 200, contentType: 'image/webp', staticPath: '/images/characters/vatson/vatson.webp' };
  return json({ error: 'capture_fixture_route_missing' }, 404);
}
