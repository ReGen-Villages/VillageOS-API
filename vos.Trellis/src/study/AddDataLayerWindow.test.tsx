import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { useRef } from 'react';
import i18n from '../i18n';

vi.mock('../api/intakeApi', () => ({
  intakeApi: {
    readFile: vi.fn(),
    sendDocument: vi.fn(),
    removeDocument: vi.fn(),
  },
}));

import { intakeApi } from '../api/intakeApi';
import { AddDataLayerWindow } from './AddDataLayerWindow';

const SESSION = { emailAddress: 'planner@example.org', projectName: 'Oasis', ticket: 'ticket-1' };
const KINDS = [
  { id: 'kind-flood', name: 'FloodExtent', colour: '#3b82f6', themes: ['Water'] },
  { id: 'kind-tree', name: 'TreeCover', colour: null, themes: [] },
];
const WORDING = { FloodExtent: { en: 'Flood extent', fr: 'Zone inondable' } };
const LAYERS = new File(['{}'], 'layers.geojson');
const PATHS = new File(['<kml/>'], 'paths.kml');

const closed = vi.fn();

function Window() {
  const ticket = useRef(SESSION.ticket);
  return (
    <AddDataLayerWindow
      session={SESSION}
      ticket={ticket}
      submissionId="submission-1"
      layerKinds={KINDS}
      wording={WORDING}
      open
      onClose={closed}
      onLayersChanged={() => {}}
    />
  );
}

const kindOf = (feature: string) => screen.getByRole('combobox', { name: `Kind of ${feature}` });
const choose = (feature: string, kind: string) => fireEvent.change(kindOf(feature), { target: { value: kind } });
const fileSection = (name: string) => screen.getByRole('region', { name });

async function added(file: File, shapeNames: (string | null)[], ticket = 'ticket-2') {
  vi.mocked(intakeApi.readFile).mockResolvedValueOnce({ largestArea: null, shapeNames, ticket });
  fireEvent.change(screen.getByLabelText('Layer file'), { target: { files: [file] } });
  await screen.findByRole('region', { name: file.name });
}

beforeEach(async () => {
  vi.clearAllMocks();
  await i18n.changeLanguage('en');
  vi.mocked(intakeApi.sendDocument).mockResolvedValue({ documentId: 'document-1', ticket: 'ticket-3' });
  vi.mocked(intakeApi.removeDocument).mockResolvedValue('ticket-4');
});

describe('adding a data layer', () => {
  it('names the reason when the intake refuses the file', async () => {
    vi.mocked(intakeApi.readFile).mockRejectedValue(
      new Error('This file could not be read as a map layer. A layer is a KML, KMZ, GeoJSON or GPX file.'),
    );
    render(<Window />);

    fireEvent.change(screen.getByLabelText('Layer file'), { target: { files: [new File(['x'], 'notes.txt')] } });

    expect(await screen.findByRole('alert')).toHaveTextContent('A layer is a KML, KMZ, GeoJSON or GPX file.');
    expect(intakeApi.readFile).toHaveBeenCalledWith(expect.any(File), 'planner@example.org', 'ticket-1');
    expect(screen.queryByRole('combobox')).toBeNull();
  });

  it('starts each feature with no kind and sends the file only once every feature has one', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment', 'Tree belt']);

    expect(kindOf('Upper catchment')).toHaveValue('');
    expect(kindOf('Tree belt')).toHaveValue('');
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled();

    choose('Upper catchment', 'kind-flood');
    fireEvent.click(screen.getByRole('button', { name: 'Send' }));
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled();
    expect(intakeApi.sendDocument).not.toHaveBeenCalled();

    choose('Tree belt', 'kind-tree');
    fireEvent.click(screen.getByRole('button', { name: 'Send' }));

    await screen.findByText('Sent');
    expect(intakeApi.sendDocument).toHaveBeenCalledWith('submission-1', LAYERS, 'ticket-2', {
      'Upper catchment': 'kind-flood',
      'Tree belt': 'kind-tree',
    });
    expect(kindOf('Tree belt')).toBeDisabled();
  });

  it('keeps the kind changed last', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment']);

    choose('Upper catchment', 'kind-flood');
    choose('Upper catchment', 'kind-tree');
    fireEvent.click(screen.getByRole('button', { name: 'Send' }));

    await screen.findByText('Sent');
    expect(intakeApi.sendDocument).toHaveBeenCalledWith('submission-1', LAYERS, 'ticket-2', { 'Upper catchment': 'kind-tree' });
  });

  it('offers the model’s layer kinds, in the page’s words where the model gives them, and no others', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment']);

    const offered = within(kindOf('Upper catchment')).getAllByRole('option');

    expect(offered.map((option) => option.textContent)).toEqual(['Choose a kind', 'Flood extent', 'TreeCover']);
    expect(offered.map((option) => (option as HTMLOptionElement).value)).toEqual(['', 'kind-flood', 'kind-tree']);
  });

  it('says a shape with no name cannot be kept', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment', null]);

    expect(within(fileSection('layers.geojson')).getByText('Shapes with no name cannot be kept as features.')).toBeInTheDocument();
  });
});

describe('removing a data layer', () => {
  it('leaves none of a file’s features, and takes a sent file out of the submission', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment'], 'ticket-2');
    await added(PATHS, ['Track'], 'ticket-2b');
    choose('Upper catchment', 'kind-flood');
    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Send' }));
    await within(fileSection('layers.geojson')).findByText('Sent');

    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Remove' }));

    await waitFor(() => expect(screen.queryByRole('region', { name: 'layers.geojson' })).toBeNull());
    expect(intakeApi.removeDocument).toHaveBeenCalledWith('submission-1', 'document-1', 'ticket-3');
    expect(screen.queryByRole('combobox', { name: 'Kind of Upper catchment' })).toBeNull();
    expect(kindOf('Track')).toBeInTheDocument();
  });

  it('removes a file not yet sent without asking the intake', async () => {
    render(<Window />);
    await added(LAYERS, ['Upper catchment']);

    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Remove' }));

    await waitFor(() => expect(screen.queryByRole('region', { name: 'layers.geojson' })).toBeNull());
    expect(intakeApi.removeDocument).not.toHaveBeenCalled();
  });

  it('keeps a sent file and names the reason when the intake refuses the removal', async () => {
    vi.mocked(intakeApi.removeDocument).mockRejectedValue(new Error('The submission is closed.'));
    render(<Window />);
    await added(LAYERS, ['Upper catchment']);
    choose('Upper catchment', 'kind-flood');
    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Send' }));
    await within(fileSection('layers.geojson')).findByText('Sent');

    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Remove' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The submission is closed.');
    expect(within(fileSection('layers.geojson')).getByText('Sent')).toBeInTheDocument();
  });
});

describe('a refused send', () => {
  it('names the reason and keeps the file to send again', async () => {
    vi.mocked(intakeApi.sendDocument).mockRejectedValue(new Error('The file is too large.'));
    render(<Window />);
    await added(LAYERS, ['Upper catchment']);
    choose('Upper catchment', 'kind-flood');

    fireEvent.click(within(fileSection('layers.geojson')).getByRole('button', { name: 'Send' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The file is too large.');
    expect(within(fileSection('layers.geojson')).getByRole('button', { name: 'Send' })).toBeEnabled();
  });
});

describe('closing the window', () => {
  it('closes from its Close button', () => {
    render(<Window />);

    fireEvent.click(screen.getByRole('button', { name: 'Close' }));

    expect(closed).toHaveBeenCalledTimes(1);
  });
});
