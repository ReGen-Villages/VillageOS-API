import { useEffect, useMemo, useRef, useState } from 'react';
import {
  heldStepParameters, resolveBindingOrRefusal, withFiguresOfTheLoadedModel, type BindingResult, type ModelIndex, type ResolveContext,
} from '../api/dashboardApi';
import { askedOfTheBroker, followsTheLoadedModel, statesRead } from '../api/bindingRefresh';
import type { Binding } from '../types/dashboard';
import { useLatest } from './useLatest';

/** A number naming one index, so what a binding waits for is one comparable value whether its
 *  answer comes from the loaded model or from the broker. */
const generations = new WeakMap<ModelIndex, number>();
let generationsGiven = 0;

function generationOf(index: ModelIndex): number {
  const known = generations.get(index);
  if (known !== undefined) return known;
  generationsGiven += 1;
  generations.set(index, generationsGiven);
  return generationsGiven;
}

function waitOf(binding: Binding, context: ResolveContext): string {
  const model = followsTheLoadedModel(binding) ? `model:${generationOf(context.index)}` : '';
  if (!askedOfTheBroker(binding)) return model;
  const versions = context.stateVersions ?? {};
  const states = statesRead(binding).map((state) => `${state}=${versions[state] ?? 0}`);
  const parameters = binding.kind === 'history' ? JSON.stringify(heldStepParameters(binding, context)) : '';
  return `${model}broker:${context.serverRefresh ?? 0}:${context.loadsApplied}:${states.join(',')}:${parameters}`;
}

/** What a binding asks and waits for, as one value that moves when — and only when — it has to be resolved
 *  again. A figure read from the loaded model follows that model; a figure the broker answers follows the
 *  states its own answer is made of, the limits a history question takes from the model, the page's cadence,
 *  and each load that replaces the page's set. A thing list narrowed to a state follows both. */
function questionOf(binding: Binding | undefined, context: ResolveContext): string {
  if (!binding) return '';
  return [JSON.stringify(binding), waitOf(binding, context), context.scopeId, context.compareArchetype].join('|');
}

export interface BindingState {
  loading: boolean;
  value: BindingResult;
  error: boolean;
  failure?: string;
}

interface Resolved {
  key: string;
  value: BindingResult;
  error: boolean;
  failure?: string;
}

const failed = (refusal: unknown) => ({
  value: null,
  error: true,
  ...(refusal instanceof Error && refusal.message ? { failure: refusal.message } : {}),
});

/** Resolve a single binding, re-running when the binding or context changes.
 *  State is only written from the async callback; `loading` is derived from
 *  whether the latest resolution matches the current request key. */
export function useBinding(binding: Binding | undefined, context: ResolveContext): BindingState {
  const key = binding ? JSON.stringify(binding) : '';
  const question = questionOf(binding, context);
  const latestContext = useLatest(context);
  const [resolved, setResolved] = useState<Resolved>({ key: '\u0000init', value: null, error: false });

  useEffect(() => {
    if (!binding) return;
    let alive = true;
    resolveBindingOrRefusal(binding, latestContext.current).then(
      (value) => alive && setResolved({ key, value, error: false }),
      (refusal) => alive && setResolved({ key, ...failed(refusal) }),
    );
    return () => {
      alive = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [question]);

  if (!binding) return { loading: false, value: null, error: false };
  const matched = resolved.key === key;
  return {
    loading: !matched,
    value: matched ? resolved.value : null,
    error: matched && resolved.error,
    ...(matched && resolved.failure ? { failure: resolved.failure } : {}),
  };
}

/** Resolves only the bindings whose question moved, and those that failed; the others keep their answers. */
export function useBindings(bindings: (Binding | undefined)[], context: ResolveContext): BindingState[] {
  const key = JSON.stringify(bindings);
  const questions = bindings.map((binding) => questionOf(binding, context));
  const everyQuestion = JSON.stringify(questions);
  const latestContext = useLatest(context);
  const answered = useRef(new Map<string, BindingState>());
  const [resolved, setResolved] = useState<{ key: string; states: BindingState[] }>({
    key: '\u0000init',
    states: [],
  });

  useEffect(() => {
    let alive = true;
    Promise.all(
      bindings.map((b, at) =>
        b
          ? answered.current.get(questions[at]) ?? resolveBindingOrRefusal(b, latestContext.current).then(
              (value): BindingState => ({ loading: false, value, error: false }),
              (refusal): BindingState => ({ loading: false, ...failed(refusal) }),
            )
          : Promise.resolve<BindingState>({ loading: false, value: null, error: false }),
      ),
    ).then((states) => {
      if (!alive) return;
      answered.current = new Map(states.flatMap((state, at) => (state.error ? [] : [[questions[at], state] as const])));
      setResolved({ key, states });
    });
    return () => {
      alive = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [everyQuestion]);

  const states = useMemo(
    () => resolved.states.map((state, at) =>
      bindings[at]?.kind === 'verdict' ? { ...state, value: withFiguresOfTheLoadedModel(state.value, context.index) } : state),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [resolved, context.index],
  );
  if (resolved.key === key && states.length === bindings.length) return states;
  return bindings.map((b) => ({ loading: !!b, value: null, error: false }));
}
