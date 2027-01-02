"use strict";
(() => {
  // vos.Tendril/node_modules/i18next/dist/esm/i18next.js
  var isString = (obj) => typeof obj === "string";
  var defer = () => {
    let res;
    let rej;
    const promise = new Promise((resolve, reject) => {
      res = resolve;
      rej = reject;
    });
    promise.resolve = res;
    promise.reject = rej;
    return promise;
  };
  var makeString = (object) => {
    if (object == null) return "";
    return "" + object;
  };
  var copy = (a, s, t2) => {
    a.forEach((m) => {
      if (s[m]) t2[m] = s[m];
    });
  };
  var lastOfPathSeparatorRegExp = /###/g;
  var cleanKey = (key) => key && key.indexOf("###") > -1 ? key.replace(lastOfPathSeparatorRegExp, ".") : key;
  var canNotTraverseDeeper = (object) => !object || isString(object);
  var getLastOfPath = (object, path, Empty) => {
    const stack = !isString(path) ? path : path.split(".");
    let stackIndex = 0;
    while (stackIndex < stack.length - 1) {
      if (canNotTraverseDeeper(object)) return {};
      const key = cleanKey(stack[stackIndex]);
      if (!object[key] && Empty) object[key] = new Empty();
      if (Object.prototype.hasOwnProperty.call(object, key)) {
        object = object[key];
      } else {
        object = {};
      }
      ++stackIndex;
    }
    if (canNotTraverseDeeper(object)) return {};
    return {
      obj: object,
      k: cleanKey(stack[stackIndex])
    };
  };
  var setPath = (object, path, newValue) => {
    const {
      obj,
      k
    } = getLastOfPath(object, path, Object);
    if (obj !== void 0 || path.length === 1) {
      obj[k] = newValue;
      return;
    }
    let e = path[path.length - 1];
    let p = path.slice(0, path.length - 1);
    let last = getLastOfPath(object, p, Object);
    while (last.obj === void 0 && p.length) {
      e = `${p[p.length - 1]}.${e}`;
      p = p.slice(0, p.length - 1);
      last = getLastOfPath(object, p, Object);
      if (last?.obj && typeof last.obj[`${last.k}.${e}`] !== "undefined") {
        last.obj = void 0;
      }
    }
    last.obj[`${last.k}.${e}`] = newValue;
  };
  var pushPath = (object, path, newValue, concat) => {
    const {
      obj,
      k
    } = getLastOfPath(object, path, Object);
    obj[k] = obj[k] || [];
    obj[k].push(newValue);
  };
  var getPath = (object, path) => {
    const {
      obj,
      k
    } = getLastOfPath(object, path);
    if (!obj) return void 0;
    if (!Object.prototype.hasOwnProperty.call(obj, k)) return void 0;
    return obj[k];
  };
  var getPathWithDefaults = (data, defaultData, key) => {
    const value = getPath(data, key);
    if (value !== void 0) {
      return value;
    }
    return getPath(defaultData, key);
  };
  var deepExtend = (target, source, overwrite) => {
    for (const prop in source) {
      if (prop !== "__proto__" && prop !== "constructor") {
        if (prop in target) {
          if (isString(target[prop]) || target[prop] instanceof String || isString(source[prop]) || source[prop] instanceof String) {
            if (overwrite) target[prop] = source[prop];
          } else {
            deepExtend(target[prop], source[prop], overwrite);
          }
        } else {
          target[prop] = source[prop];
        }
      }
    }
    return target;
  };
  var regexEscape = (str) => str.replace(/[\-\[\]\/\{\}\(\)\*\+\?\.\\\^\$\|]/g, "\\$&");
  var _entityMap = {
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#39;",
    "/": "&#x2F;"
  };
  var escape = (data) => {
    if (isString(data)) {
      return data.replace(/[&<>"'\/]/g, (s) => _entityMap[s]);
    }
    return data;
  };
  var RegExpCache = class {
    constructor(capacity) {
      this.capacity = capacity;
      this.regExpMap = /* @__PURE__ */ new Map();
      this.regExpQueue = [];
    }
    getRegExp(pattern) {
      const regExpFromCache = this.regExpMap.get(pattern);
      if (regExpFromCache !== void 0) {
        return regExpFromCache;
      }
      const regExpNew = new RegExp(pattern);
      if (this.regExpQueue.length === this.capacity) {
        this.regExpMap.delete(this.regExpQueue.shift());
      }
      this.regExpMap.set(pattern, regExpNew);
      this.regExpQueue.push(pattern);
      return regExpNew;
    }
  };
  var chars = [" ", ",", "?", "!", ";"];
  var looksLikeObjectPathRegExpCache = new RegExpCache(20);
  var looksLikeObjectPath = (key, nsSeparator, keySeparator) => {
    nsSeparator = nsSeparator || "";
    keySeparator = keySeparator || "";
    const possibleChars = chars.filter((c) => nsSeparator.indexOf(c) < 0 && keySeparator.indexOf(c) < 0);
    if (possibleChars.length === 0) return true;
    const r = looksLikeObjectPathRegExpCache.getRegExp(`(${possibleChars.map((c) => c === "?" ? "\\?" : c).join("|")})`);
    let matched = !r.test(key);
    if (!matched) {
      const ki = key.indexOf(keySeparator);
      if (ki > 0 && !r.test(key.substring(0, ki))) {
        matched = true;
      }
    }
    return matched;
  };
  var deepFind = (obj, path, keySeparator = ".") => {
    if (!obj) return void 0;
    if (obj[path]) {
      if (!Object.prototype.hasOwnProperty.call(obj, path)) return void 0;
      return obj[path];
    }
    const tokens = path.split(keySeparator);
    let current = obj;
    for (let i = 0; i < tokens.length; ) {
      if (!current || typeof current !== "object") {
        return void 0;
      }
      let next;
      let nextPath = "";
      for (let j = i; j < tokens.length; ++j) {
        if (j !== i) {
          nextPath += keySeparator;
        }
        nextPath += tokens[j];
        next = current[nextPath];
        if (next !== void 0) {
          if (["string", "number", "boolean"].indexOf(typeof next) > -1 && j < tokens.length - 1) {
            continue;
          }
          i += j - i + 1;
          break;
        }
      }
      current = next;
    }
    return current;
  };
  var getCleanedCode = (code) => code?.replace(/_/g, "-");
  var consoleLogger = {
    type: "logger",
    log(args) {
      this.output("log", args);
    },
    warn(args) {
      this.output("warn", args);
    },
    error(args) {
      this.output("error", args);
    },
    output(type, args) {
      console?.[type]?.apply?.(console, args);
    }
  };
  var Logger = class _Logger {
    constructor(concreteLogger, options = {}) {
      this.init(concreteLogger, options);
    }
    init(concreteLogger, options = {}) {
      this.prefix = options.prefix || "i18next:";
      this.logger = concreteLogger || consoleLogger;
      this.options = options;
      this.debug = options.debug;
    }
    log(...args) {
      return this.forward(args, "log", "", true);
    }
    warn(...args) {
      return this.forward(args, "warn", "", true);
    }
    error(...args) {
      return this.forward(args, "error", "");
    }
    deprecate(...args) {
      return this.forward(args, "warn", "WARNING DEPRECATED: ", true);
    }
    forward(args, lvl, prefix, debugOnly) {
      if (debugOnly && !this.debug) return null;
      if (isString(args[0])) args[0] = `${prefix}${this.prefix} ${args[0]}`;
      return this.logger[lvl](args);
    }
    create(moduleName) {
      return new _Logger(this.logger, {
        ...{
          prefix: `${this.prefix}:${moduleName}:`
        },
        ...this.options
      });
    }
    clone(options) {
      options = options || this.options;
      options.prefix = options.prefix || this.prefix;
      return new _Logger(this.logger, options);
    }
  };
  var baseLogger = new Logger();
  var EventEmitter = class {
    constructor() {
      this.observers = {};
    }
    on(events, listener) {
      events.split(" ").forEach((event) => {
        if (!this.observers[event]) this.observers[event] = /* @__PURE__ */ new Map();
        const numListeners = this.observers[event].get(listener) || 0;
        this.observers[event].set(listener, numListeners + 1);
      });
      return this;
    }
    off(event, listener) {
      if (!this.observers[event]) return;
      if (!listener) {
        delete this.observers[event];
        return;
      }
      this.observers[event].delete(listener);
    }
    emit(event, ...args) {
      if (this.observers[event]) {
        const cloned = Array.from(this.observers[event].entries());
        cloned.forEach(([observer, numTimesAdded]) => {
          for (let i = 0; i < numTimesAdded; i++) {
            observer(...args);
          }
        });
      }
      if (this.observers["*"]) {
        const cloned = Array.from(this.observers["*"].entries());
        cloned.forEach(([observer, numTimesAdded]) => {
          for (let i = 0; i < numTimesAdded; i++) {
            observer.apply(observer, [event, ...args]);
          }
        });
      }
    }
  };
  var ResourceStore = class extends EventEmitter {
    constructor(data, options = {
      ns: ["translation"],
      defaultNS: "translation"
    }) {
      super();
      this.data = data || {};
      this.options = options;
      if (this.options.keySeparator === void 0) {
        this.options.keySeparator = ".";
      }
      if (this.options.ignoreJSONStructure === void 0) {
        this.options.ignoreJSONStructure = true;
      }
    }
    addNamespaces(ns) {
      if (this.options.ns.indexOf(ns) < 0) {
        this.options.ns.push(ns);
      }
    }
    removeNamespaces(ns) {
      const index = this.options.ns.indexOf(ns);
      if (index > -1) {
        this.options.ns.splice(index, 1);
      }
    }
    getResource(lng, ns, key, options = {}) {
      const keySeparator = options.keySeparator !== void 0 ? options.keySeparator : this.options.keySeparator;
      const ignoreJSONStructure = options.ignoreJSONStructure !== void 0 ? options.ignoreJSONStructure : this.options.ignoreJSONStructure;
      let path;
      if (lng.indexOf(".") > -1) {
        path = lng.split(".");
      } else {
        path = [lng, ns];
        if (key) {
          if (Array.isArray(key)) {
            path.push(...key);
          } else if (isString(key) && keySeparator) {
            path.push(...key.split(keySeparator));
          } else {
            path.push(key);
          }
        }
      }
      const result = getPath(this.data, path);
      if (!result && !ns && !key && lng.indexOf(".") > -1) {
        lng = path[0];
        ns = path[1];
        key = path.slice(2).join(".");
      }
      if (result || !ignoreJSONStructure || !isString(key)) return result;
      return deepFind(this.data?.[lng]?.[ns], key, keySeparator);
    }
    addResource(lng, ns, key, value, options = {
      silent: false
    }) {
      const keySeparator = options.keySeparator !== void 0 ? options.keySeparator : this.options.keySeparator;
      let path = [lng, ns];
      if (key) path = path.concat(keySeparator ? key.split(keySeparator) : key);
      if (lng.indexOf(".") > -1) {
        path = lng.split(".");
        value = ns;
        ns = path[1];
      }
      this.addNamespaces(ns);
      setPath(this.data, path, value);
      if (!options.silent) this.emit("added", lng, ns, key, value);
    }
    addResources(lng, ns, resources, options = {
      silent: false
    }) {
      for (const m in resources) {
        if (isString(resources[m]) || Array.isArray(resources[m])) this.addResource(lng, ns, m, resources[m], {
          silent: true
        });
      }
      if (!options.silent) this.emit("added", lng, ns, resources);
    }
    addResourceBundle(lng, ns, resources, deep, overwrite, options = {
      silent: false,
      skipCopy: false
    }) {
      let path = [lng, ns];
      if (lng.indexOf(".") > -1) {
        path = lng.split(".");
        deep = resources;
        resources = ns;
        ns = path[1];
      }
      this.addNamespaces(ns);
      let pack = getPath(this.data, path) || {};
      if (!options.skipCopy) resources = JSON.parse(JSON.stringify(resources));
      if (deep) {
        deepExtend(pack, resources, overwrite);
      } else {
        pack = {
          ...pack,
          ...resources
        };
      }
      setPath(this.data, path, pack);
      if (!options.silent) this.emit("added", lng, ns, resources);
    }
    removeResourceBundle(lng, ns) {
      if (this.hasResourceBundle(lng, ns)) {
        delete this.data[lng][ns];
      }
      this.removeNamespaces(ns);
      this.emit("removed", lng, ns);
    }
    hasResourceBundle(lng, ns) {
      return this.getResource(lng, ns) !== void 0;
    }
    getResourceBundle(lng, ns) {
      if (!ns) ns = this.options.defaultNS;
      return this.getResource(lng, ns);
    }
    getDataByLanguage(lng) {
      return this.data[lng];
    }
    hasLanguageSomeTranslations(lng) {
      const data = this.getDataByLanguage(lng);
      const n = data && Object.keys(data) || [];
      return !!n.find((v) => data[v] && Object.keys(data[v]).length > 0);
    }
    toJSON() {
      return this.data;
    }
  };
  var postProcessor = {
    processors: {},
    addPostProcessor(module) {
      this.processors[module.name] = module;
    },
    handle(processors, value, key, options, translator) {
      processors.forEach((processor) => {
        value = this.processors[processor]?.process(value, key, options, translator) ?? value;
      });
      return value;
    }
  };
  var PATH_KEY = /* @__PURE__ */ Symbol("i18next/PATH_KEY");
  function createProxy() {
    const state = [];
    const handler = /* @__PURE__ */ Object.create(null);
    let proxy;
    handler.get = (target, key) => {
      proxy?.revoke?.();
      if (key === PATH_KEY) return state;
      state.push(key);
      proxy = Proxy.revocable(target, handler);
      return proxy.proxy;
    };
    return Proxy.revocable(/* @__PURE__ */ Object.create(null), handler).proxy;
  }
  function keysFromSelector(selector, opts) {
    const {
      [PATH_KEY]: path
    } = selector(createProxy());
    const keySeparator = opts?.keySeparator ?? ".";
    const nsSeparator = opts?.nsSeparator ?? ":";
    if (path.length > 1 && nsSeparator) {
      const ns = opts?.ns;
      const nsArray = Array.isArray(ns) ? ns : null;
      if (nsArray && nsArray.length > 1 && nsArray.slice(1).includes(path[0])) {
        return `${path[0]}${nsSeparator}${path.slice(1).join(keySeparator)}`;
      }
    }
    return path.join(keySeparator);
  }
  var checkedLoadedFor = {};
  var shouldHandleAsObject = (res) => !isString(res) && typeof res !== "boolean" && typeof res !== "number";
  var Translator = class _Translator extends EventEmitter {
    constructor(services, options = {}) {
      super();
      copy(["resourceStore", "languageUtils", "pluralResolver", "interpolator", "backendConnector", "i18nFormat", "utils"], services, this);
      this.options = options;
      if (this.options.keySeparator === void 0) {
        this.options.keySeparator = ".";
      }
      this.logger = baseLogger.create("translator");
    }
    changeLanguage(lng) {
      if (lng) this.language = lng;
    }
    exists(key, o = {
      interpolation: {}
    }) {
      const opt = {
        ...o
      };
      if (key == null) return false;
      const resolved = this.resolve(key, opt);
      if (resolved?.res === void 0) return false;
      const isObject = shouldHandleAsObject(resolved.res);
      if (opt.returnObjects === false && isObject) {
        return false;
      }
      return true;
    }
    extractFromKey(key, opt) {
      let nsSeparator = opt.nsSeparator !== void 0 ? opt.nsSeparator : this.options.nsSeparator;
      if (nsSeparator === void 0) nsSeparator = ":";
      const keySeparator = opt.keySeparator !== void 0 ? opt.keySeparator : this.options.keySeparator;
      let namespaces = opt.ns || this.options.defaultNS || [];
      const wouldCheckForNsInKey = nsSeparator && key.indexOf(nsSeparator) > -1;
      const seemsNaturalLanguage = !this.options.userDefinedKeySeparator && !opt.keySeparator && !this.options.userDefinedNsSeparator && !opt.nsSeparator && !looksLikeObjectPath(key, nsSeparator, keySeparator);
      if (wouldCheckForNsInKey && !seemsNaturalLanguage) {
        const m = key.match(this.interpolator.nestingRegexp);
        if (m && m.length > 0) {
          return {
            key,
            namespaces: isString(namespaces) ? [namespaces] : namespaces
          };
        }
        const parts = key.split(nsSeparator);
        if (nsSeparator !== keySeparator || nsSeparator === keySeparator && this.options.ns.indexOf(parts[0]) > -1) namespaces = parts.shift();
        key = parts.join(keySeparator);
      }
      return {
        key,
        namespaces: isString(namespaces) ? [namespaces] : namespaces
      };
    }
    translate(keys, o, lastKey) {
      let opt = typeof o === "object" ? {
        ...o
      } : o;
      if (typeof opt !== "object" && this.options.overloadTranslationOptionHandler) {
        opt = this.options.overloadTranslationOptionHandler(arguments);
      }
      if (typeof opt === "object") opt = {
        ...opt
      };
      if (!opt) opt = {};
      if (keys == null) return "";
      if (typeof keys === "function") keys = keysFromSelector(keys, {
        ...this.options,
        ...opt
      });
      if (!Array.isArray(keys)) keys = [String(keys)];
      keys = keys.map((k) => typeof k === "function" ? keysFromSelector(k, {
        ...this.options,
        ...opt
      }) : String(k));
      const returnDetails = opt.returnDetails !== void 0 ? opt.returnDetails : this.options.returnDetails;
      const keySeparator = opt.keySeparator !== void 0 ? opt.keySeparator : this.options.keySeparator;
      const {
        key,
        namespaces
      } = this.extractFromKey(keys[keys.length - 1], opt);
      const namespace = namespaces[namespaces.length - 1];
      let nsSeparator = opt.nsSeparator !== void 0 ? opt.nsSeparator : this.options.nsSeparator;
      if (nsSeparator === void 0) nsSeparator = ":";
      const lng = opt.lng || this.language;
      const appendNamespaceToCIMode = opt.appendNamespaceToCIMode || this.options.appendNamespaceToCIMode;
      if (lng?.toLowerCase() === "cimode") {
        if (appendNamespaceToCIMode) {
          if (returnDetails) {
            return {
              res: `${namespace}${nsSeparator}${key}`,
              usedKey: key,
              exactUsedKey: key,
              usedLng: lng,
              usedNS: namespace,
              usedParams: this.getUsedParamsDetails(opt)
            };
          }
          return `${namespace}${nsSeparator}${key}`;
        }
        if (returnDetails) {
          return {
            res: key,
            usedKey: key,
            exactUsedKey: key,
            usedLng: lng,
            usedNS: namespace,
            usedParams: this.getUsedParamsDetails(opt)
          };
        }
        return key;
      }
      const resolved = this.resolve(keys, opt);
      let res = resolved?.res;
      const resUsedKey = resolved?.usedKey || key;
      const resExactUsedKey = resolved?.exactUsedKey || key;
      const noObject = ["[object Number]", "[object Function]", "[object RegExp]"];
      const joinArrays = opt.joinArrays !== void 0 ? opt.joinArrays : this.options.joinArrays;
      const handleAsObjectInI18nFormat = !this.i18nFormat || this.i18nFormat.handleAsObject;
      const needsPluralHandling = opt.count !== void 0 && !isString(opt.count);
      const hasDefaultValue = _Translator.hasDefaultValue(opt);
      const defaultValueSuffix = needsPluralHandling ? this.pluralResolver.getSuffix(lng, opt.count, opt) : "";
      const defaultValueSuffixOrdinalFallback = opt.ordinal && needsPluralHandling ? this.pluralResolver.getSuffix(lng, opt.count, {
        ordinal: false
      }) : "";
      const needsZeroSuffixLookup = needsPluralHandling && !opt.ordinal && opt.count === 0;
      const defaultValue = needsZeroSuffixLookup && opt[`defaultValue${this.options.pluralSeparator}zero`] || opt[`defaultValue${defaultValueSuffix}`] || opt[`defaultValue${defaultValueSuffixOrdinalFallback}`] || opt.defaultValue;
      let resForObjHndl = res;
      if (handleAsObjectInI18nFormat && !res && hasDefaultValue) {
        resForObjHndl = defaultValue;
      }
      const handleAsObject = shouldHandleAsObject(resForObjHndl);
      const resType = Object.prototype.toString.apply(resForObjHndl);
      if (handleAsObjectInI18nFormat && resForObjHndl && handleAsObject && noObject.indexOf(resType) < 0 && !(isString(joinArrays) && Array.isArray(resForObjHndl))) {
        if (!opt.returnObjects && !this.options.returnObjects) {
          if (!this.options.returnedObjectHandler) {
            this.logger.warn("accessing an object - but returnObjects options is not enabled!");
          }
          const r = this.options.returnedObjectHandler ? this.options.returnedObjectHandler(resUsedKey, resForObjHndl, {
            ...opt,
            ns: namespaces
          }) : `key '${key} (${this.language})' returned an object instead of string.`;
          if (returnDetails) {
            resolved.res = r;
            resolved.usedParams = this.getUsedParamsDetails(opt);
            return resolved;
          }
          return r;
        }
        if (keySeparator) {
          const resTypeIsArray = Array.isArray(resForObjHndl);
          const copy2 = resTypeIsArray ? [] : {};
          const newKeyToUse = resTypeIsArray ? resExactUsedKey : resUsedKey;
          for (const m in resForObjHndl) {
            if (Object.prototype.hasOwnProperty.call(resForObjHndl, m)) {
              const deepKey = `${newKeyToUse}${keySeparator}${m}`;
              if (hasDefaultValue && !res) {
                copy2[m] = this.translate(deepKey, {
                  ...opt,
                  defaultValue: shouldHandleAsObject(defaultValue) ? defaultValue[m] : void 0,
                  ...{
                    joinArrays: false,
                    ns: namespaces
                  }
                });
              } else {
                copy2[m] = this.translate(deepKey, {
                  ...opt,
                  ...{
                    joinArrays: false,
                    ns: namespaces
                  }
                });
              }
              if (copy2[m] === deepKey) copy2[m] = resForObjHndl[m];
            }
          }
          res = copy2;
        }
      } else if (handleAsObjectInI18nFormat && isString(joinArrays) && Array.isArray(res)) {
        res = res.join(joinArrays);
        if (res) res = this.extendTranslation(res, keys, opt, lastKey);
      } else {
        let usedDefault = false;
        let usedKey = false;
        if (!this.isValidLookup(res) && hasDefaultValue) {
          usedDefault = true;
          res = defaultValue;
        }
        if (!this.isValidLookup(res)) {
          usedKey = true;
          res = key;
        }
        const missingKeyNoValueFallbackToKey = opt.missingKeyNoValueFallbackToKey || this.options.missingKeyNoValueFallbackToKey;
        const resForMissing = missingKeyNoValueFallbackToKey && usedKey ? void 0 : res;
        const updateMissing = hasDefaultValue && defaultValue !== res && this.options.updateMissing;
        if (usedKey || usedDefault || updateMissing) {
          this.logger.log(updateMissing ? "updateKey" : "missingKey", lng, namespace, key, updateMissing ? defaultValue : res);
          if (keySeparator) {
            const fk = this.resolve(key, {
              ...opt,
              keySeparator: false
            });
            if (fk && fk.res) this.logger.warn("Seems the loaded translations were in flat JSON format instead of nested. Either set keySeparator: false on init or make sure your translations are published in nested format.");
          }
          let lngs = [];
          const fallbackLngs = this.languageUtils.getFallbackCodes(this.options.fallbackLng, opt.lng || this.language);
          if (this.options.saveMissingTo === "fallback" && fallbackLngs && fallbackLngs[0]) {
            for (let i = 0; i < fallbackLngs.length; i++) {
              lngs.push(fallbackLngs[i]);
            }
          } else if (this.options.saveMissingTo === "all") {
            lngs = this.languageUtils.toResolveHierarchy(opt.lng || this.language);
          } else {
            lngs.push(opt.lng || this.language);
          }
          const send = (l, k, specificDefaultValue) => {
            const defaultForMissing = hasDefaultValue && specificDefaultValue !== res ? specificDefaultValue : resForMissing;
            if (this.options.missingKeyHandler) {
              this.options.missingKeyHandler(l, namespace, k, defaultForMissing, updateMissing, opt);
            } else if (this.backendConnector?.saveMissing) {
              this.backendConnector.saveMissing(l, namespace, k, defaultForMissing, updateMissing, opt);
            }
            this.emit("missingKey", l, namespace, k, res);
          };
          if (this.options.saveMissing) {
            if (this.options.saveMissingPlurals && needsPluralHandling) {
              lngs.forEach((language) => {
                const suffixes = this.pluralResolver.getSuffixes(language, opt);
                if (needsZeroSuffixLookup && opt[`defaultValue${this.options.pluralSeparator}zero`] && suffixes.indexOf(`${this.options.pluralSeparator}zero`) < 0) {
                  suffixes.push(`${this.options.pluralSeparator}zero`);
                }
                suffixes.forEach((suffix) => {
                  send([language], key + suffix, opt[`defaultValue${suffix}`] || defaultValue);
                });
              });
            } else {
              send(lngs, key, defaultValue);
            }
          }
        }
        res = this.extendTranslation(res, keys, opt, resolved, lastKey);
        if (usedKey && res === key && this.options.appendNamespaceToMissingKey) {
          res = `${namespace}${nsSeparator}${key}`;
        }
        if ((usedKey || usedDefault) && this.options.parseMissingKeyHandler) {
          res = this.options.parseMissingKeyHandler(this.options.appendNamespaceToMissingKey ? `${namespace}${nsSeparator}${key}` : key, usedDefault ? res : void 0, opt);
        }
      }
      if (returnDetails) {
        resolved.res = res;
        resolved.usedParams = this.getUsedParamsDetails(opt);
        return resolved;
      }
      return res;
    }
    extendTranslation(res, key, opt, resolved, lastKey) {
      if (this.i18nFormat?.parse) {
        res = this.i18nFormat.parse(res, {
          ...this.options.interpolation.defaultVariables,
          ...opt
        }, opt.lng || this.language || resolved.usedLng, resolved.usedNS, resolved.usedKey, {
          resolved
        });
      } else if (!opt.skipInterpolation) {
        if (opt.interpolation) this.interpolator.init({
          ...opt,
          ...{
            interpolation: {
              ...this.options.interpolation,
              ...opt.interpolation
            }
          }
        });
        const skipOnVariables = isString(res) && (opt?.interpolation?.skipOnVariables !== void 0 ? opt.interpolation.skipOnVariables : this.options.interpolation.skipOnVariables);
        let nestBef;
        if (skipOnVariables) {
          const nb = res.match(this.interpolator.nestingRegexp);
          nestBef = nb && nb.length;
        }
        let data = opt.replace && !isString(opt.replace) ? opt.replace : opt;
        if (this.options.interpolation.defaultVariables) data = {
          ...this.options.interpolation.defaultVariables,
          ...data
        };
        res = this.interpolator.interpolate(res, data, opt.lng || this.language || resolved.usedLng, opt);
        if (skipOnVariables) {
          const na = res.match(this.interpolator.nestingRegexp);
          const nestAft = na && na.length;
          if (nestBef < nestAft) opt.nest = false;
        }
        if (!opt.lng && resolved && resolved.res) opt.lng = this.language || resolved.usedLng;
        if (opt.nest !== false) res = this.interpolator.nest(res, (...args) => {
          if (lastKey?.[0] === args[0] && !opt.context) {
            this.logger.warn(`It seems you are nesting recursively key: ${args[0]} in key: ${key[0]}`);
            return null;
          }
          return this.translate(...args, key);
        }, opt);
        if (opt.interpolation) this.interpolator.reset();
      }
      const postProcess = opt.postProcess || this.options.postProcess;
      const postProcessorNames = isString(postProcess) ? [postProcess] : postProcess;
      if (res != null && postProcessorNames?.length && opt.applyPostProcessor !== false) {
        res = postProcessor.handle(postProcessorNames, res, key, this.options && this.options.postProcessPassResolved ? {
          i18nResolved: {
            ...resolved,
            usedParams: this.getUsedParamsDetails(opt)
          },
          ...opt
        } : opt, this);
      }
      return res;
    }
    resolve(keys, opt = {}) {
      let found;
      let usedKey;
      let exactUsedKey;
      let usedLng;
      let usedNS;
      if (isString(keys)) keys = [keys];
      if (Array.isArray(keys)) keys = keys.map((k) => typeof k === "function" ? keysFromSelector(k, {
        ...this.options,
        ...opt
      }) : k);
      keys.forEach((k) => {
        if (this.isValidLookup(found)) return;
        const extracted = this.extractFromKey(k, opt);
        const key = extracted.key;
        usedKey = key;
        let namespaces = extracted.namespaces;
        if (this.options.fallbackNS) namespaces = namespaces.concat(this.options.fallbackNS);
        const needsPluralHandling = opt.count !== void 0 && !isString(opt.count);
        const needsZeroSuffixLookup = needsPluralHandling && !opt.ordinal && opt.count === 0;
        const needsContextHandling = opt.context !== void 0 && (isString(opt.context) || typeof opt.context === "number") && opt.context !== "";
        const codes = opt.lngs ? opt.lngs : this.languageUtils.toResolveHierarchy(opt.lng || this.language, opt.fallbackLng);
        namespaces.forEach((ns) => {
          if (this.isValidLookup(found)) return;
          usedNS = ns;
          if (!checkedLoadedFor[`${codes[0]}-${ns}`] && this.utils?.hasLoadedNamespace && !this.utils?.hasLoadedNamespace(usedNS)) {
            checkedLoadedFor[`${codes[0]}-${ns}`] = true;
            this.logger.warn(`key "${usedKey}" for languages "${codes.join(", ")}" won't get resolved as namespace "${usedNS}" was not yet loaded`, "This means something IS WRONG in your setup. You access the t function before i18next.init / i18next.loadNamespace / i18next.changeLanguage was done. Wait for the callback or Promise to resolve before accessing it!!!");
          }
          codes.forEach((code) => {
            if (this.isValidLookup(found)) return;
            usedLng = code;
            const finalKeys = [key];
            if (this.i18nFormat?.addLookupKeys) {
              this.i18nFormat.addLookupKeys(finalKeys, key, code, ns, opt);
            } else {
              let pluralSuffix;
              if (needsPluralHandling) pluralSuffix = this.pluralResolver.getSuffix(code, opt.count, opt);
              const zeroSuffix = `${this.options.pluralSeparator}zero`;
              const ordinalPrefix = `${this.options.pluralSeparator}ordinal${this.options.pluralSeparator}`;
              if (needsPluralHandling) {
                if (opt.ordinal && pluralSuffix.indexOf(ordinalPrefix) === 0) {
                  finalKeys.push(key + pluralSuffix.replace(ordinalPrefix, this.options.pluralSeparator));
                }
                finalKeys.push(key + pluralSuffix);
                if (needsZeroSuffixLookup) {
                  finalKeys.push(key + zeroSuffix);
                }
              }
              if (needsContextHandling) {
                const contextKey = `${key}${this.options.contextSeparator || "_"}${opt.context}`;
                finalKeys.push(contextKey);
                if (needsPluralHandling) {
                  if (opt.ordinal && pluralSuffix.indexOf(ordinalPrefix) === 0) {
                    finalKeys.push(contextKey + pluralSuffix.replace(ordinalPrefix, this.options.pluralSeparator));
                  }
                  finalKeys.push(contextKey + pluralSuffix);
                  if (needsZeroSuffixLookup) {
                    finalKeys.push(contextKey + zeroSuffix);
                  }
                }
              }
            }
            let possibleKey;
            while (possibleKey = finalKeys.pop()) {
              if (!this.isValidLookup(found)) {
                exactUsedKey = possibleKey;
                found = this.getResource(code, ns, possibleKey, opt);
              }
            }
          });
        });
      });
      return {
        res: found,
        usedKey,
        exactUsedKey,
        usedLng,
        usedNS
      };
    }
    isValidLookup(res) {
      return res !== void 0 && !(!this.options.returnNull && res === null) && !(!this.options.returnEmptyString && res === "");
    }
    getResource(code, ns, key, options = {}) {
      if (this.i18nFormat?.getResource) return this.i18nFormat.getResource(code, ns, key, options);
      return this.resourceStore.getResource(code, ns, key, options);
    }
    getUsedParamsDetails(options = {}) {
      const optionsKeys = ["defaultValue", "ordinal", "context", "replace", "lng", "lngs", "fallbackLng", "ns", "keySeparator", "nsSeparator", "returnObjects", "returnDetails", "joinArrays", "postProcess", "interpolation"];
      const useOptionsReplaceForData = options.replace && !isString(options.replace);
      let data = useOptionsReplaceForData ? options.replace : options;
      if (useOptionsReplaceForData && typeof options.count !== "undefined") {
        data.count = options.count;
      }
      if (this.options.interpolation.defaultVariables) {
        data = {
          ...this.options.interpolation.defaultVariables,
          ...data
        };
      }
      if (!useOptionsReplaceForData) {
        data = {
          ...data
        };
        for (const key of optionsKeys) {
          delete data[key];
        }
      }
      return data;
    }
    static hasDefaultValue(options) {
      const prefix = "defaultValue";
      for (const option in options) {
        if (Object.prototype.hasOwnProperty.call(options, option) && prefix === option.substring(0, prefix.length) && void 0 !== options[option]) {
          return true;
        }
      }
      return false;
    }
  };
  var LanguageUtil = class {
    constructor(options) {
      this.options = options;
      this.supportedLngs = this.options.supportedLngs || false;
      this.logger = baseLogger.create("languageUtils");
    }
    getScriptPartFromCode(code) {
      code = getCleanedCode(code);
      if (!code || code.indexOf("-") < 0) return null;
      const p = code.split("-");
      if (p.length === 2) return null;
      p.pop();
      if (p[p.length - 1].toLowerCase() === "x") return null;
      return this.formatLanguageCode(p.join("-"));
    }
    getLanguagePartFromCode(code) {
      code = getCleanedCode(code);
      if (!code || code.indexOf("-") < 0) return code;
      const p = code.split("-");
      return this.formatLanguageCode(p[0]);
    }
    formatLanguageCode(code) {
      if (isString(code) && code.indexOf("-") > -1) {
        let formattedCode;
        try {
          formattedCode = Intl.getCanonicalLocales(code)[0];
        } catch (e) {
        }
        if (formattedCode && this.options.lowerCaseLng) {
          formattedCode = formattedCode.toLowerCase();
        }
        if (formattedCode) return formattedCode;
        if (this.options.lowerCaseLng) {
          return code.toLowerCase();
        }
        return code;
      }
      return this.options.cleanCode || this.options.lowerCaseLng ? code.toLowerCase() : code;
    }
    isSupportedCode(code) {
      if (this.options.load === "languageOnly" || this.options.nonExplicitSupportedLngs) {
        code = this.getLanguagePartFromCode(code);
      }
      return !this.supportedLngs || !this.supportedLngs.length || this.supportedLngs.indexOf(code) > -1;
    }
    getBestMatchFromCodes(codes) {
      if (!codes) return null;
      let found;
      codes.forEach((code) => {
        if (found) return;
        const cleanedLng = this.formatLanguageCode(code);
        if (!this.options.supportedLngs || this.isSupportedCode(cleanedLng)) found = cleanedLng;
      });
      if (!found && this.options.supportedLngs) {
        codes.forEach((code) => {
          if (found) return;
          const lngScOnly = this.getScriptPartFromCode(code);
          if (this.isSupportedCode(lngScOnly)) return found = lngScOnly;
          const lngOnly = this.getLanguagePartFromCode(code);
          if (this.isSupportedCode(lngOnly)) return found = lngOnly;
          found = this.options.supportedLngs.find((supportedLng) => {
            if (supportedLng === lngOnly) return supportedLng;
            if (supportedLng.indexOf("-") < 0 && lngOnly.indexOf("-") < 0) return;
            if (supportedLng.indexOf("-") > 0 && lngOnly.indexOf("-") < 0 && supportedLng.substring(0, supportedLng.indexOf("-")) === lngOnly) return supportedLng;
            if (supportedLng.indexOf(lngOnly) === 0 && lngOnly.length > 1) return supportedLng;
          });
        });
      }
      if (!found) found = this.getFallbackCodes(this.options.fallbackLng)[0];
      return found;
    }
    getFallbackCodes(fallbacks, code) {
      if (!fallbacks) return [];
      if (typeof fallbacks === "function") fallbacks = fallbacks(code);
      if (isString(fallbacks)) fallbacks = [fallbacks];
      if (Array.isArray(fallbacks)) return fallbacks;
      if (!code) return fallbacks.default || [];
      let found = fallbacks[code];
      if (!found) found = fallbacks[this.getScriptPartFromCode(code)];
      if (!found) found = fallbacks[this.formatLanguageCode(code)];
      if (!found) found = fallbacks[this.getLanguagePartFromCode(code)];
      if (!found) found = fallbacks.default;
      return found || [];
    }
    toResolveHierarchy(code, fallbackCode) {
      const fallbackCodes = this.getFallbackCodes((fallbackCode === false ? [] : fallbackCode) || this.options.fallbackLng || [], code);
      const codes = [];
      const addCode = (c) => {
        if (!c) return;
        if (this.isSupportedCode(c)) {
          codes.push(c);
        } else {
          this.logger.warn(`rejecting language code not found in supportedLngs: ${c}`);
        }
      };
      if (isString(code) && (code.indexOf("-") > -1 || code.indexOf("_") > -1)) {
        if (this.options.load !== "languageOnly") addCode(this.formatLanguageCode(code));
        if (this.options.load !== "languageOnly" && this.options.load !== "currentOnly") addCode(this.getScriptPartFromCode(code));
        if (this.options.load !== "currentOnly") addCode(this.getLanguagePartFromCode(code));
      } else if (isString(code)) {
        addCode(this.formatLanguageCode(code));
      }
      fallbackCodes.forEach((fc) => {
        if (codes.indexOf(fc) < 0) addCode(this.formatLanguageCode(fc));
      });
      return codes;
    }
  };
  var suffixesOrder = {
    zero: 0,
    one: 1,
    two: 2,
    few: 3,
    many: 4,
    other: 5
  };
  var dummyRule = {
    select: (count) => count === 1 ? "one" : "other",
    resolvedOptions: () => ({
      pluralCategories: ["one", "other"]
    })
  };
  var PluralResolver = class {
    constructor(languageUtils, options = {}) {
      this.languageUtils = languageUtils;
      this.options = options;
      this.logger = baseLogger.create("pluralResolver");
      this.pluralRulesCache = {};
    }
    clearCache() {
      this.pluralRulesCache = {};
    }
    getRule(code, options = {}) {
      const cleanedCode = getCleanedCode(code === "dev" ? "en" : code);
      const type = options.ordinal ? "ordinal" : "cardinal";
      const cacheKey = JSON.stringify({
        cleanedCode,
        type
      });
      if (cacheKey in this.pluralRulesCache) {
        return this.pluralRulesCache[cacheKey];
      }
      let rule;
      try {
        rule = new Intl.PluralRules(cleanedCode, {
          type
        });
      } catch (err) {
        if (typeof Intl === "undefined") {
          this.logger.error("No Intl support, please use an Intl polyfill!");
          return dummyRule;
        }
        if (!code.match(/-|_/)) return dummyRule;
        const lngPart = this.languageUtils.getLanguagePartFromCode(code);
        rule = this.getRule(lngPart, options);
      }
      this.pluralRulesCache[cacheKey] = rule;
      return rule;
    }
    needsPlural(code, options = {}) {
      let rule = this.getRule(code, options);
      if (!rule) rule = this.getRule("dev", options);
      return rule?.resolvedOptions().pluralCategories.length > 1;
    }
    getPluralFormsOfKey(code, key, options = {}) {
      return this.getSuffixes(code, options).map((suffix) => `${key}${suffix}`);
    }
    getSuffixes(code, options = {}) {
      let rule = this.getRule(code, options);
      if (!rule) rule = this.getRule("dev", options);
      if (!rule) return [];
      return rule.resolvedOptions().pluralCategories.sort((pluralCategory1, pluralCategory2) => suffixesOrder[pluralCategory1] - suffixesOrder[pluralCategory2]).map((pluralCategory) => `${this.options.prepend}${options.ordinal ? `ordinal${this.options.prepend}` : ""}${pluralCategory}`);
    }
    getSuffix(code, count, options = {}) {
      const rule = this.getRule(code, options);
      if (rule) {
        return `${this.options.prepend}${options.ordinal ? `ordinal${this.options.prepend}` : ""}${rule.select(count)}`;
      }
      this.logger.warn(`no plural rule found for: ${code}`);
      return this.getSuffix("dev", count, options);
    }
  };
  var deepFindWithDefaults = (data, defaultData, key, keySeparator = ".", ignoreJSONStructure = true) => {
    let path = getPathWithDefaults(data, defaultData, key);
    if (!path && ignoreJSONStructure && isString(key)) {
      path = deepFind(data, key, keySeparator);
      if (path === void 0) path = deepFind(defaultData, key, keySeparator);
    }
    return path;
  };
  var regexSafe = (val) => val.replace(/\$/g, "$$$$");
  var Interpolator = class {
    constructor(options = {}) {
      this.logger = baseLogger.create("interpolator");
      this.options = options;
      this.format = options?.interpolation?.format || ((value) => value);
      this.init(options);
    }
    init(options = {}) {
      if (!options.interpolation) options.interpolation = {
        escapeValue: true
      };
      const {
        escape: escape$1,
        escapeValue,
        useRawValueToEscape,
        prefix,
        prefixEscaped,
        suffix,
        suffixEscaped,
        formatSeparator,
        unescapeSuffix,
        unescapePrefix,
        nestingPrefix,
        nestingPrefixEscaped,
        nestingSuffix,
        nestingSuffixEscaped,
        nestingOptionsSeparator,
        maxReplaces,
        alwaysFormat
      } = options.interpolation;
      this.escape = escape$1 !== void 0 ? escape$1 : escape;
      this.escapeValue = escapeValue !== void 0 ? escapeValue : true;
      this.useRawValueToEscape = useRawValueToEscape !== void 0 ? useRawValueToEscape : false;
      this.prefix = prefix ? regexEscape(prefix) : prefixEscaped || "{{";
      this.suffix = suffix ? regexEscape(suffix) : suffixEscaped || "}}";
      this.formatSeparator = formatSeparator || ",";
      this.unescapePrefix = unescapeSuffix ? "" : unescapePrefix || "-";
      this.unescapeSuffix = this.unescapePrefix ? "" : unescapeSuffix || "";
      this.nestingPrefix = nestingPrefix ? regexEscape(nestingPrefix) : nestingPrefixEscaped || regexEscape("$t(");
      this.nestingSuffix = nestingSuffix ? regexEscape(nestingSuffix) : nestingSuffixEscaped || regexEscape(")");
      this.nestingOptionsSeparator = nestingOptionsSeparator || ",";
      this.maxReplaces = maxReplaces || 1e3;
      this.alwaysFormat = alwaysFormat !== void 0 ? alwaysFormat : false;
      this.resetRegExp();
    }
    reset() {
      if (this.options) this.init(this.options);
    }
    resetRegExp() {
      const getOrResetRegExp = (existingRegExp, pattern) => {
        if (existingRegExp?.source === pattern) {
          existingRegExp.lastIndex = 0;
          return existingRegExp;
        }
        return new RegExp(pattern, "g");
      };
      this.regexp = getOrResetRegExp(this.regexp, `${this.prefix}(.+?)${this.suffix}`);
      this.regexpUnescape = getOrResetRegExp(this.regexpUnescape, `${this.prefix}${this.unescapePrefix}(.+?)${this.unescapeSuffix}${this.suffix}`);
      this.nestingRegexp = getOrResetRegExp(this.nestingRegexp, `${this.nestingPrefix}((?:[^()"']+|"[^"]*"|'[^']*'|\\((?:[^()]|"[^"]*"|'[^']*')*\\))*?)${this.nestingSuffix}`);
    }
    interpolate(str, data, lng, options) {
      let match;
      let value;
      let replaces;
      const defaultData = this.options && this.options.interpolation && this.options.interpolation.defaultVariables || {};
      const handleFormat = (key) => {
        if (key.indexOf(this.formatSeparator) < 0) {
          const path = deepFindWithDefaults(data, defaultData, key, this.options.keySeparator, this.options.ignoreJSONStructure);
          return this.alwaysFormat ? this.format(path, void 0, lng, {
            ...options,
            ...data,
            interpolationkey: key
          }) : path;
        }
        const p = key.split(this.formatSeparator);
        const k = p.shift().trim();
        const f = p.join(this.formatSeparator).trim();
        return this.format(deepFindWithDefaults(data, defaultData, k, this.options.keySeparator, this.options.ignoreJSONStructure), f, lng, {
          ...options,
          ...data,
          interpolationkey: k
        });
      };
      this.resetRegExp();
      const missingInterpolationHandler = options?.missingInterpolationHandler || this.options.missingInterpolationHandler;
      const skipOnVariables = options?.interpolation?.skipOnVariables !== void 0 ? options.interpolation.skipOnVariables : this.options.interpolation.skipOnVariables;
      const todos = [{
        regex: this.regexpUnescape,
        safeValue: (val) => regexSafe(val)
      }, {
        regex: this.regexp,
        safeValue: (val) => this.escapeValue ? regexSafe(this.escape(val)) : regexSafe(val)
      }];
      todos.forEach((todo) => {
        replaces = 0;
        while (match = todo.regex.exec(str)) {
          const matchedVar = match[1].trim();
          value = handleFormat(matchedVar);
          if (value === void 0) {
            if (typeof missingInterpolationHandler === "function") {
              const temp = missingInterpolationHandler(str, match, options);
              value = isString(temp) ? temp : "";
            } else if (options && Object.prototype.hasOwnProperty.call(options, matchedVar)) {
              value = "";
            } else if (skipOnVariables) {
              value = match[0];
              continue;
            } else {
              this.logger.warn(`missed to pass in variable ${matchedVar} for interpolating ${str}`);
              value = "";
            }
          } else if (!isString(value) && !this.useRawValueToEscape) {
            value = makeString(value);
          }
          const safeValue = todo.safeValue(value);
          str = str.replace(match[0], safeValue);
          if (skipOnVariables) {
            todo.regex.lastIndex += value.length;
            todo.regex.lastIndex -= match[0].length;
          } else {
            todo.regex.lastIndex = 0;
          }
          replaces++;
          if (replaces >= this.maxReplaces) {
            break;
          }
        }
      });
      return str;
    }
    nest(str, fc, options = {}) {
      let match;
      let value;
      let clonedOptions;
      const handleHasOptions = (key, inheritedOptions) => {
        const sep = this.nestingOptionsSeparator;
        if (key.indexOf(sep) < 0) return key;
        const c = key.split(new RegExp(`${regexEscape(sep)}[ ]*{`));
        let optionsString = `{${c[1]}`;
        key = c[0];
        optionsString = this.interpolate(optionsString, clonedOptions);
        const matchedSingleQuotes = optionsString.match(/'/g);
        const matchedDoubleQuotes = optionsString.match(/"/g);
        if ((matchedSingleQuotes?.length ?? 0) % 2 === 0 && !matchedDoubleQuotes || (matchedDoubleQuotes?.length ?? 0) % 2 !== 0) {
          optionsString = optionsString.replace(/'/g, '"');
        }
        try {
          clonedOptions = JSON.parse(optionsString);
          if (inheritedOptions) clonedOptions = {
            ...inheritedOptions,
            ...clonedOptions
          };
        } catch (e) {
          this.logger.warn(`failed parsing options string in nesting for key ${key}`, e);
          return `${key}${sep}${optionsString}`;
        }
        if (clonedOptions.defaultValue && clonedOptions.defaultValue.indexOf(this.prefix) > -1) delete clonedOptions.defaultValue;
        return key;
      };
      while (match = this.nestingRegexp.exec(str)) {
        let formatters = [];
        clonedOptions = {
          ...options
        };
        clonedOptions = clonedOptions.replace && !isString(clonedOptions.replace) ? clonedOptions.replace : clonedOptions;
        clonedOptions.applyPostProcessor = false;
        delete clonedOptions.defaultValue;
        const keyEndIndex = /{.*}/.test(match[1]) ? match[1].lastIndexOf("}") + 1 : match[1].indexOf(this.formatSeparator);
        if (keyEndIndex !== -1) {
          formatters = match[1].slice(keyEndIndex).split(this.formatSeparator).map((elem) => elem.trim()).filter(Boolean);
          match[1] = match[1].slice(0, keyEndIndex);
        }
        value = fc(handleHasOptions.call(this, match[1].trim(), clonedOptions), clonedOptions);
        if (value && match[0] === str && !isString(value)) return value;
        if (!isString(value)) value = makeString(value);
        if (!value) {
          this.logger.warn(`missed to resolve ${match[1]} for nesting ${str}`);
          value = "";
        }
        if (formatters.length) {
          value = formatters.reduce((v, f) => this.format(v, f, options.lng, {
            ...options,
            interpolationkey: match[1].trim()
          }), value.trim());
        }
        str = str.replace(match[0], value);
        this.regexp.lastIndex = 0;
      }
      return str;
    }
  };
  var parseFormatStr = (formatStr) => {
    let formatName = formatStr.toLowerCase().trim();
    const formatOptions = {};
    if (formatStr.indexOf("(") > -1) {
      const p = formatStr.split("(");
      formatName = p[0].toLowerCase().trim();
      const optStr = p[1].substring(0, p[1].length - 1);
      if (formatName === "currency" && optStr.indexOf(":") < 0) {
        if (!formatOptions.currency) formatOptions.currency = optStr.trim();
      } else if (formatName === "relativetime" && optStr.indexOf(":") < 0) {
        if (!formatOptions.range) formatOptions.range = optStr.trim();
      } else {
        const opts = optStr.split(";");
        opts.forEach((opt) => {
          if (opt) {
            const [key, ...rest] = opt.split(":");
            const val = rest.join(":").trim().replace(/^'+|'+$/g, "");
            const trimmedKey = key.trim();
            if (!formatOptions[trimmedKey]) formatOptions[trimmedKey] = val;
            if (val === "false") formatOptions[trimmedKey] = false;
            if (val === "true") formatOptions[trimmedKey] = true;
            if (!isNaN(val)) formatOptions[trimmedKey] = parseInt(val, 10);
          }
        });
      }
    }
    return {
      formatName,
      formatOptions
    };
  };
  var createCachedFormatter = (fn) => {
    const cache = {};
    return (v, l, o) => {
      let optForCache = o;
      if (o && o.interpolationkey && o.formatParams && o.formatParams[o.interpolationkey] && o[o.interpolationkey]) {
        optForCache = {
          ...optForCache,
          [o.interpolationkey]: void 0
        };
      }
      const key = l + JSON.stringify(optForCache);
      let frm = cache[key];
      if (!frm) {
        frm = fn(getCleanedCode(l), o);
        cache[key] = frm;
      }
      return frm(v);
    };
  };
  var createNonCachedFormatter = (fn) => (v, l, o) => fn(getCleanedCode(l), o)(v);
  var Formatter = class {
    constructor(options = {}) {
      this.logger = baseLogger.create("formatter");
      this.options = options;
      this.init(options);
    }
    init(services, options = {
      interpolation: {}
    }) {
      this.formatSeparator = options.interpolation.formatSeparator || ",";
      const cf = options.cacheInBuiltFormats ? createCachedFormatter : createNonCachedFormatter;
      this.formats = {
        number: cf((lng, opt) => {
          const formatter = new Intl.NumberFormat(lng, {
            ...opt
          });
          return (val) => formatter.format(val);
        }),
        currency: cf((lng, opt) => {
          const formatter = new Intl.NumberFormat(lng, {
            ...opt,
            style: "currency"
          });
          return (val) => formatter.format(val);
        }),
        datetime: cf((lng, opt) => {
          const formatter = new Intl.DateTimeFormat(lng, {
            ...opt
          });
          return (val) => formatter.format(val);
        }),
        relativetime: cf((lng, opt) => {
          const formatter = new Intl.RelativeTimeFormat(lng, {
            ...opt
          });
          return (val) => formatter.format(val, opt.range || "day");
        }),
        list: cf((lng, opt) => {
          const formatter = new Intl.ListFormat(lng, {
            ...opt
          });
          return (val) => formatter.format(val);
        })
      };
    }
    add(name, fc) {
      this.formats[name.toLowerCase().trim()] = fc;
    }
    addCached(name, fc) {
      this.formats[name.toLowerCase().trim()] = createCachedFormatter(fc);
    }
    format(value, format, lng, options = {}) {
      const formats2 = format.split(this.formatSeparator);
      if (formats2.length > 1 && formats2[0].indexOf("(") > 1 && formats2[0].indexOf(")") < 0 && formats2.find((f) => f.indexOf(")") > -1)) {
        const lastIndex = formats2.findIndex((f) => f.indexOf(")") > -1);
        formats2[0] = [formats2[0], ...formats2.splice(1, lastIndex)].join(this.formatSeparator);
      }
      const result = formats2.reduce((mem, f) => {
        const {
          formatName,
          formatOptions
        } = parseFormatStr(f);
        if (this.formats[formatName]) {
          let formatted = mem;
          try {
            const valOptions = options?.formatParams?.[options.interpolationkey] || {};
            const l = valOptions.locale || valOptions.lng || options.locale || options.lng || lng;
            formatted = this.formats[formatName](mem, l, {
              ...formatOptions,
              ...options,
              ...valOptions
            });
          } catch (error) {
            this.logger.warn(error);
          }
          return formatted;
        } else {
          this.logger.warn(`there was no format function for ${formatName}`);
        }
        return mem;
      }, value);
      return result;
    }
  };
  var removePending = (q, name) => {
    if (q.pending[name] !== void 0) {
      delete q.pending[name];
      q.pendingCount--;
    }
  };
  var Connector = class extends EventEmitter {
    constructor(backend, store, services, options = {}) {
      super();
      this.backend = backend;
      this.store = store;
      this.services = services;
      this.languageUtils = services.languageUtils;
      this.options = options;
      this.logger = baseLogger.create("backendConnector");
      this.waitingReads = [];
      this.maxParallelReads = options.maxParallelReads || 10;
      this.readingCalls = 0;
      this.maxRetries = options.maxRetries >= 0 ? options.maxRetries : 5;
      this.retryTimeout = options.retryTimeout >= 1 ? options.retryTimeout : 350;
      this.state = {};
      this.queue = [];
      this.backend?.init?.(services, options.backend, options);
    }
    queueLoad(languages, namespaces, options, callback) {
      const toLoad = {};
      const pending = {};
      const toLoadLanguages = {};
      const toLoadNamespaces = {};
      languages.forEach((lng) => {
        let hasAllNamespaces = true;
        namespaces.forEach((ns) => {
          const name = `${lng}|${ns}`;
          if (!options.reload && this.store.hasResourceBundle(lng, ns)) {
            this.state[name] = 2;
          } else if (this.state[name] < 0) ;
          else if (this.state[name] === 1) {
            if (pending[name] === void 0) pending[name] = true;
          } else {
            this.state[name] = 1;
            hasAllNamespaces = false;
            if (pending[name] === void 0) pending[name] = true;
            if (toLoad[name] === void 0) toLoad[name] = true;
            if (toLoadNamespaces[ns] === void 0) toLoadNamespaces[ns] = true;
          }
        });
        if (!hasAllNamespaces) toLoadLanguages[lng] = true;
      });
      if (Object.keys(toLoad).length || Object.keys(pending).length) {
        this.queue.push({
          pending,
          pendingCount: Object.keys(pending).length,
          loaded: {},
          errors: [],
          callback
        });
      }
      return {
        toLoad: Object.keys(toLoad),
        pending: Object.keys(pending),
        toLoadLanguages: Object.keys(toLoadLanguages),
        toLoadNamespaces: Object.keys(toLoadNamespaces)
      };
    }
    loaded(name, err, data) {
      const s = name.split("|");
      const lng = s[0];
      const ns = s[1];
      if (err) this.emit("failedLoading", lng, ns, err);
      if (!err && data) {
        this.store.addResourceBundle(lng, ns, data, void 0, void 0, {
          skipCopy: true
        });
      }
      this.state[name] = err ? -1 : 2;
      if (err && data) this.state[name] = 0;
      const loaded = {};
      this.queue.forEach((q) => {
        pushPath(q.loaded, [lng], ns);
        removePending(q, name);
        if (err) q.errors.push(err);
        if (q.pendingCount === 0 && !q.done) {
          Object.keys(q.loaded).forEach((l) => {
            if (!loaded[l]) loaded[l] = {};
            const loadedKeys = q.loaded[l];
            if (loadedKeys.length) {
              loadedKeys.forEach((n) => {
                if (loaded[l][n] === void 0) loaded[l][n] = true;
              });
            }
          });
          q.done = true;
          if (q.errors.length) {
            q.callback(q.errors);
          } else {
            q.callback();
          }
        }
      });
      this.emit("loaded", loaded);
      this.queue = this.queue.filter((q) => !q.done);
    }
    read(lng, ns, fcName, tried = 0, wait = this.retryTimeout, callback) {
      if (!lng.length) return callback(null, {});
      if (this.readingCalls >= this.maxParallelReads) {
        this.waitingReads.push({
          lng,
          ns,
          fcName,
          tried,
          wait,
          callback
        });
        return;
      }
      this.readingCalls++;
      const resolver = (err, data) => {
        this.readingCalls--;
        if (this.waitingReads.length > 0) {
          const next = this.waitingReads.shift();
          this.read(next.lng, next.ns, next.fcName, next.tried, next.wait, next.callback);
        }
        if (err && data && tried < this.maxRetries) {
          setTimeout(() => {
            this.read.call(this, lng, ns, fcName, tried + 1, wait * 2, callback);
          }, wait);
          return;
        }
        callback(err, data);
      };
      const fc = this.backend[fcName].bind(this.backend);
      if (fc.length === 2) {
        try {
          const r = fc(lng, ns);
          if (r && typeof r.then === "function") {
            r.then((data) => resolver(null, data)).catch(resolver);
          } else {
            resolver(null, r);
          }
        } catch (err) {
          resolver(err);
        }
        return;
      }
      return fc(lng, ns, resolver);
    }
    prepareLoading(languages, namespaces, options = {}, callback) {
      if (!this.backend) {
        this.logger.warn("No backend was added via i18next.use. Will not load resources.");
        return callback && callback();
      }
      if (isString(languages)) languages = this.languageUtils.toResolveHierarchy(languages);
      if (isString(namespaces)) namespaces = [namespaces];
      const toLoad = this.queueLoad(languages, namespaces, options, callback);
      if (!toLoad.toLoad.length) {
        if (!toLoad.pending.length) callback();
        return null;
      }
      toLoad.toLoad.forEach((name) => {
        this.loadOne(name);
      });
    }
    load(languages, namespaces, callback) {
      this.prepareLoading(languages, namespaces, {}, callback);
    }
    reload(languages, namespaces, callback) {
      this.prepareLoading(languages, namespaces, {
        reload: true
      }, callback);
    }
    loadOne(name, prefix = "") {
      const s = name.split("|");
      const lng = s[0];
      const ns = s[1];
      this.read(lng, ns, "read", void 0, void 0, (err, data) => {
        if (err) this.logger.warn(`${prefix}loading namespace ${ns} for language ${lng} failed`, err);
        if (!err && data) this.logger.log(`${prefix}loaded namespace ${ns} for language ${lng}`, data);
        this.loaded(name, err, data);
      });
    }
    saveMissing(languages, namespace, key, fallbackValue, isUpdate, options = {}, clb = () => {
    }) {
      if (this.services?.utils?.hasLoadedNamespace && !this.services?.utils?.hasLoadedNamespace(namespace)) {
        this.logger.warn(`did not save key "${key}" as the namespace "${namespace}" was not yet loaded`, "This means something IS WRONG in your setup. You access the t function before i18next.init / i18next.loadNamespace / i18next.changeLanguage was done. Wait for the callback or Promise to resolve before accessing it!!!");
        return;
      }
      if (key === void 0 || key === null || key === "") return;
      if (this.backend?.create) {
        const opts = {
          ...options,
          isUpdate
        };
        const fc = this.backend.create.bind(this.backend);
        if (fc.length < 6) {
          try {
            let r;
            if (fc.length === 5) {
              r = fc(languages, namespace, key, fallbackValue, opts);
            } else {
              r = fc(languages, namespace, key, fallbackValue);
            }
            if (r && typeof r.then === "function") {
              r.then((data) => clb(null, data)).catch(clb);
            } else {
              clb(null, r);
            }
          } catch (err) {
            clb(err);
          }
        } else {
          fc(languages, namespace, key, fallbackValue, clb, opts);
        }
      }
      if (!languages || !languages[0]) return;
      this.store.addResource(languages[0], namespace, key, fallbackValue);
    }
  };
  var get = () => ({
    debug: false,
    initAsync: true,
    ns: ["translation"],
    defaultNS: ["translation"],
    fallbackLng: ["dev"],
    fallbackNS: false,
    supportedLngs: false,
    nonExplicitSupportedLngs: false,
    load: "all",
    preload: false,
    simplifyPluralSuffix: true,
    keySeparator: ".",
    nsSeparator: ":",
    pluralSeparator: "_",
    contextSeparator: "_",
    partialBundledLanguages: false,
    saveMissing: false,
    updateMissing: false,
    saveMissingTo: "fallback",
    saveMissingPlurals: true,
    missingKeyHandler: false,
    missingInterpolationHandler: false,
    postProcess: false,
    postProcessPassResolved: false,
    returnNull: false,
    returnEmptyString: true,
    returnObjects: false,
    joinArrays: false,
    returnedObjectHandler: false,
    parseMissingKeyHandler: false,
    appendNamespaceToMissingKey: false,
    appendNamespaceToCIMode: false,
    overloadTranslationOptionHandler: (args) => {
      let ret = {};
      if (typeof args[1] === "object") ret = args[1];
      if (isString(args[1])) ret.defaultValue = args[1];
      if (isString(args[2])) ret.tDescription = args[2];
      if (typeof args[2] === "object" || typeof args[3] === "object") {
        const options = args[3] || args[2];
        Object.keys(options).forEach((key) => {
          ret[key] = options[key];
        });
      }
      return ret;
    },
    interpolation: {
      escapeValue: true,
      format: (value) => value,
      prefix: "{{",
      suffix: "}}",
      formatSeparator: ",",
      unescapePrefix: "-",
      nestingPrefix: "$t(",
      nestingSuffix: ")",
      nestingOptionsSeparator: ",",
      maxReplaces: 1e3,
      skipOnVariables: true
    },
    cacheInBuiltFormats: true
  });
  var transformOptions = (options) => {
    if (isString(options.ns)) options.ns = [options.ns];
    if (isString(options.fallbackLng)) options.fallbackLng = [options.fallbackLng];
    if (isString(options.fallbackNS)) options.fallbackNS = [options.fallbackNS];
    if (options.supportedLngs?.indexOf?.("cimode") < 0) {
      options.supportedLngs = options.supportedLngs.concat(["cimode"]);
    }
    if (typeof options.initImmediate === "boolean") options.initAsync = options.initImmediate;
    return options;
  };
  var noop = () => {
  };
  var bindMemberFunctions = (inst) => {
    const mems = Object.getOwnPropertyNames(Object.getPrototypeOf(inst));
    mems.forEach((mem) => {
      if (typeof inst[mem] === "function") {
        inst[mem] = inst[mem].bind(inst);
      }
    });
  };
  var SUPPORT_NOTICE_KEY = "__i18next_supportNoticeShown";
  var getSupportNoticeShown = () => {
    if (typeof globalThis !== "undefined" && !!globalThis[SUPPORT_NOTICE_KEY]) return true;
    if (typeof process !== "undefined" && process.env && process.env.I18NEXT_NO_SUPPORT_NOTICE) return true;
    if (typeof process !== "undefined" && process.env && false) return true;
    return false;
  };
  var setSupportNoticeShown = () => {
    if (typeof globalThis !== "undefined") globalThis[SUPPORT_NOTICE_KEY] = true;
  };
  var usesLocize = (inst) => {
    if (inst?.modules?.backend?.name?.indexOf("Locize") > 0) return true;
    if (inst?.modules?.backend?.constructor?.name?.indexOf("Locize") > 0) return true;
    if (inst?.options?.backend?.backends) {
      if (inst.options.backend.backends.some((b) => b?.name?.indexOf("Locize") > 0 || b?.constructor?.name?.indexOf("Locize") > 0)) return true;
    }
    if (inst?.options?.backend?.projectId) return true;
    if (inst?.options?.backend?.backendOptions) {
      if (inst.options.backend.backendOptions.some((b) => b?.projectId)) return true;
    }
    return false;
  };
  var I18n = class _I18n extends EventEmitter {
    constructor(options = {}, callback) {
      super();
      this.options = transformOptions(options);
      this.services = {};
      this.logger = baseLogger;
      this.modules = {
        external: []
      };
      bindMemberFunctions(this);
      if (callback && !this.isInitialized && !options.isClone) {
        if (!this.options.initAsync) {
          this.init(options, callback);
          return this;
        }
        setTimeout(() => {
          this.init(options, callback);
        }, 0);
      }
    }
    init(options = {}, callback) {
      this.isInitializing = true;
      if (typeof options === "function") {
        callback = options;
        options = {};
      }
      if (options.defaultNS == null && options.ns) {
        if (isString(options.ns)) {
          options.defaultNS = options.ns;
        } else if (options.ns.indexOf("translation") < 0) {
          options.defaultNS = options.ns[0];
        }
      }
      const defOpts = get();
      this.options = {
        ...defOpts,
        ...this.options,
        ...transformOptions(options)
      };
      this.options.interpolation = {
        ...defOpts.interpolation,
        ...this.options.interpolation
      };
      if (options.keySeparator !== void 0) {
        this.options.userDefinedKeySeparator = options.keySeparator;
      }
      if (options.nsSeparator !== void 0) {
        this.options.userDefinedNsSeparator = options.nsSeparator;
      }
      if (typeof this.options.overloadTranslationOptionHandler !== "function") {
        this.options.overloadTranslationOptionHandler = defOpts.overloadTranslationOptionHandler;
      }
      if (this.options.showSupportNotice !== false && !usesLocize(this) && !getSupportNoticeShown()) {
        if (typeof console !== "undefined" && typeof console.info !== "undefined") console.info("🌐 i18next is made possible by our own product, Locize — consider powering your project with managed localization (AI, CDN, integrations): https://locize.com 💙");
        setSupportNoticeShown();
      }
      const createClassOnDemand = (ClassOrObject) => {
        if (!ClassOrObject) return null;
        if (typeof ClassOrObject === "function") return new ClassOrObject();
        return ClassOrObject;
      };
      if (!this.options.isClone) {
        if (this.modules.logger) {
          baseLogger.init(createClassOnDemand(this.modules.logger), this.options);
        } else {
          baseLogger.init(null, this.options);
        }
        let formatter;
        if (this.modules.formatter) {
          formatter = this.modules.formatter;
        } else {
          formatter = Formatter;
        }
        const lu = new LanguageUtil(this.options);
        this.store = new ResourceStore(this.options.resources, this.options);
        const s = this.services;
        s.logger = baseLogger;
        s.resourceStore = this.store;
        s.languageUtils = lu;
        s.pluralResolver = new PluralResolver(lu, {
          prepend: this.options.pluralSeparator,
          simplifyPluralSuffix: this.options.simplifyPluralSuffix
        });
        const usingLegacyFormatFunction = this.options.interpolation.format && this.options.interpolation.format !== defOpts.interpolation.format;
        if (usingLegacyFormatFunction) {
          this.logger.deprecate(`init: you are still using the legacy format function, please use the new approach: https://www.i18next.com/translation-function/formatting`);
        }
        if (formatter && (!this.options.interpolation.format || this.options.interpolation.format === defOpts.interpolation.format)) {
          s.formatter = createClassOnDemand(formatter);
          if (s.formatter.init) s.formatter.init(s, this.options);
          this.options.interpolation.format = s.formatter.format.bind(s.formatter);
        }
        s.interpolator = new Interpolator(this.options);
        s.utils = {
          hasLoadedNamespace: this.hasLoadedNamespace.bind(this)
        };
        s.backendConnector = new Connector(createClassOnDemand(this.modules.backend), s.resourceStore, s, this.options);
        s.backendConnector.on("*", (event, ...args) => {
          this.emit(event, ...args);
        });
        if (this.modules.languageDetector) {
          s.languageDetector = createClassOnDemand(this.modules.languageDetector);
          if (s.languageDetector.init) s.languageDetector.init(s, this.options.detection, this.options);
        }
        if (this.modules.i18nFormat) {
          s.i18nFormat = createClassOnDemand(this.modules.i18nFormat);
          if (s.i18nFormat.init) s.i18nFormat.init(this);
        }
        this.translator = new Translator(this.services, this.options);
        this.translator.on("*", (event, ...args) => {
          this.emit(event, ...args);
        });
        this.modules.external.forEach((m) => {
          if (m.init) m.init(this);
        });
      }
      this.format = this.options.interpolation.format;
      if (!callback) callback = noop;
      if (this.options.fallbackLng && !this.services.languageDetector && !this.options.lng) {
        const codes = this.services.languageUtils.getFallbackCodes(this.options.fallbackLng);
        if (codes.length > 0 && codes[0] !== "dev") this.options.lng = codes[0];
      }
      if (!this.services.languageDetector && !this.options.lng) {
        this.logger.warn("init: no languageDetector is used and no lng is defined");
      }
      const storeApi = ["getResource", "hasResourceBundle", "getResourceBundle", "getDataByLanguage"];
      storeApi.forEach((fcName) => {
        this[fcName] = (...args) => this.store[fcName](...args);
      });
      const storeApiChained = ["addResource", "addResources", "addResourceBundle", "removeResourceBundle"];
      storeApiChained.forEach((fcName) => {
        this[fcName] = (...args) => {
          this.store[fcName](...args);
          return this;
        };
      });
      const deferred = defer();
      const load = () => {
        const finish = (err, t2) => {
          this.isInitializing = false;
          if (this.isInitialized && !this.initializedStoreOnce) this.logger.warn("init: i18next is already initialized. You should call init just once!");
          this.isInitialized = true;
          if (!this.options.isClone) this.logger.log("initialized", this.options);
          this.emit("initialized", this.options);
          deferred.resolve(t2);
          callback(err, t2);
        };
        if (this.languages && !this.isInitialized) return finish(null, this.t.bind(this));
        this.changeLanguage(this.options.lng, finish);
      };
      if (this.options.resources || !this.options.initAsync) {
        load();
      } else {
        setTimeout(load, 0);
      }
      return deferred;
    }
    loadResources(language, callback = noop) {
      let usedCallback = callback;
      const usedLng = isString(language) ? language : this.language;
      if (typeof language === "function") usedCallback = language;
      if (!this.options.resources || this.options.partialBundledLanguages) {
        if (usedLng?.toLowerCase() === "cimode" && (!this.options.preload || this.options.preload.length === 0)) return usedCallback();
        const toLoad = [];
        const append = (lng) => {
          if (!lng) return;
          if (lng === "cimode") return;
          const lngs = this.services.languageUtils.toResolveHierarchy(lng);
          lngs.forEach((l) => {
            if (l === "cimode") return;
            if (toLoad.indexOf(l) < 0) toLoad.push(l);
          });
        };
        if (!usedLng) {
          const fallbacks = this.services.languageUtils.getFallbackCodes(this.options.fallbackLng);
          fallbacks.forEach((l) => append(l));
        } else {
          append(usedLng);
        }
        this.options.preload?.forEach?.((l) => append(l));
        this.services.backendConnector.load(toLoad, this.options.ns, (e) => {
          if (!e && !this.resolvedLanguage && this.language) this.setResolvedLanguage(this.language);
          usedCallback(e);
        });
      } else {
        usedCallback(null);
      }
    }
    reloadResources(lngs, ns, callback) {
      const deferred = defer();
      if (typeof lngs === "function") {
        callback = lngs;
        lngs = void 0;
      }
      if (typeof ns === "function") {
        callback = ns;
        ns = void 0;
      }
      if (!lngs) lngs = this.languages;
      if (!ns) ns = this.options.ns;
      if (!callback) callback = noop;
      this.services.backendConnector.reload(lngs, ns, (err) => {
        deferred.resolve();
        callback(err);
      });
      return deferred;
    }
    use(module) {
      if (!module) throw new Error("You are passing an undefined module! Please check the object you are passing to i18next.use()");
      if (!module.type) throw new Error("You are passing a wrong module! Please check the object you are passing to i18next.use()");
      if (module.type === "backend") {
        this.modules.backend = module;
      }
      if (module.type === "logger" || module.log && module.warn && module.error) {
        this.modules.logger = module;
      }
      if (module.type === "languageDetector") {
        this.modules.languageDetector = module;
      }
      if (module.type === "i18nFormat") {
        this.modules.i18nFormat = module;
      }
      if (module.type === "postProcessor") {
        postProcessor.addPostProcessor(module);
      }
      if (module.type === "formatter") {
        this.modules.formatter = module;
      }
      if (module.type === "3rdParty") {
        this.modules.external.push(module);
      }
      return this;
    }
    setResolvedLanguage(l) {
      if (!l || !this.languages) return;
      if (["cimode", "dev"].indexOf(l) > -1) return;
      for (let li = 0; li < this.languages.length; li++) {
        const lngInLngs = this.languages[li];
        if (["cimode", "dev"].indexOf(lngInLngs) > -1) continue;
        if (this.store.hasLanguageSomeTranslations(lngInLngs)) {
          this.resolvedLanguage = lngInLngs;
          break;
        }
      }
      if (!this.resolvedLanguage && this.languages.indexOf(l) < 0 && this.store.hasLanguageSomeTranslations(l)) {
        this.resolvedLanguage = l;
        this.languages.unshift(l);
      }
    }
    changeLanguage(lng, callback) {
      this.isLanguageChangingTo = lng;
      const deferred = defer();
      this.emit("languageChanging", lng);
      const setLngProps = (l) => {
        this.language = l;
        this.languages = this.services.languageUtils.toResolveHierarchy(l);
        this.resolvedLanguage = void 0;
        this.setResolvedLanguage(l);
      };
      const done = (err, l) => {
        if (l) {
          if (this.isLanguageChangingTo === lng) {
            setLngProps(l);
            this.translator.changeLanguage(l);
            this.isLanguageChangingTo = void 0;
            this.emit("languageChanged", l);
            this.logger.log("languageChanged", l);
          }
        } else {
          this.isLanguageChangingTo = void 0;
        }
        deferred.resolve((...args) => this.t(...args));
        if (callback) callback(err, (...args) => this.t(...args));
      };
      const setLng = (lngs) => {
        if (!lng && !lngs && this.services.languageDetector) lngs = [];
        const fl = isString(lngs) ? lngs : lngs && lngs[0];
        const l = this.store.hasLanguageSomeTranslations(fl) ? fl : this.services.languageUtils.getBestMatchFromCodes(isString(lngs) ? [lngs] : lngs);
        if (l) {
          if (!this.language) {
            setLngProps(l);
          }
          if (!this.translator.language) this.translator.changeLanguage(l);
          this.services.languageDetector?.cacheUserLanguage?.(l);
        }
        this.loadResources(l, (err) => {
          done(err, l);
        });
      };
      if (!lng && this.services.languageDetector && !this.services.languageDetector.async) {
        setLng(this.services.languageDetector.detect());
      } else if (!lng && this.services.languageDetector && this.services.languageDetector.async) {
        if (this.services.languageDetector.detect.length === 0) {
          this.services.languageDetector.detect().then(setLng);
        } else {
          this.services.languageDetector.detect(setLng);
        }
      } else {
        setLng(lng);
      }
      return deferred;
    }
    getFixedT(lng, ns, keyPrefix) {
      const fixedT = (key, opts, ...rest) => {
        let o;
        if (typeof opts !== "object") {
          o = this.options.overloadTranslationOptionHandler([key, opts].concat(rest));
        } else {
          o = {
            ...opts
          };
        }
        o.lng = o.lng || fixedT.lng;
        o.lngs = o.lngs || fixedT.lngs;
        o.ns = o.ns || fixedT.ns;
        if (o.keyPrefix !== "") o.keyPrefix = o.keyPrefix || keyPrefix || fixedT.keyPrefix;
        const selectorOpts = {
          ...this.options,
          ...o
        };
        if (typeof o.keyPrefix === "function") o.keyPrefix = keysFromSelector(o.keyPrefix, selectorOpts);
        const keySeparator = this.options.keySeparator || ".";
        let resultKey;
        if (o.keyPrefix && Array.isArray(key)) {
          resultKey = key.map((k) => {
            if (typeof k === "function") k = keysFromSelector(k, selectorOpts);
            return `${o.keyPrefix}${keySeparator}${k}`;
          });
        } else {
          if (typeof key === "function") key = keysFromSelector(key, selectorOpts);
          resultKey = o.keyPrefix ? `${o.keyPrefix}${keySeparator}${key}` : key;
        }
        return this.t(resultKey, o);
      };
      if (isString(lng)) {
        fixedT.lng = lng;
      } else {
        fixedT.lngs = lng;
      }
      fixedT.ns = ns;
      fixedT.keyPrefix = keyPrefix;
      return fixedT;
    }
    t(...args) {
      return this.translator?.translate(...args);
    }
    exists(...args) {
      return this.translator?.exists(...args);
    }
    setDefaultNamespace(ns) {
      this.options.defaultNS = ns;
    }
    hasLoadedNamespace(ns, options = {}) {
      if (!this.isInitialized) {
        this.logger.warn("hasLoadedNamespace: i18next was not initialized", this.languages);
        return false;
      }
      if (!this.languages || !this.languages.length) {
        this.logger.warn("hasLoadedNamespace: i18n.languages were undefined or empty", this.languages);
        return false;
      }
      const lng = options.lng || this.resolvedLanguage || this.languages[0];
      const fallbackLng = this.options ? this.options.fallbackLng : false;
      const lastLng = this.languages[this.languages.length - 1];
      if (lng.toLowerCase() === "cimode") return true;
      const loadNotPending = (l, n) => {
        const loadState = this.services.backendConnector.state[`${l}|${n}`];
        return loadState === -1 || loadState === 0 || loadState === 2;
      };
      if (options.precheck) {
        const preResult = options.precheck(this, loadNotPending);
        if (preResult !== void 0) return preResult;
      }
      if (this.hasResourceBundle(lng, ns)) return true;
      if (!this.services.backendConnector.backend || this.options.resources && !this.options.partialBundledLanguages) return true;
      if (loadNotPending(lng, ns) && (!fallbackLng || loadNotPending(lastLng, ns))) return true;
      return false;
    }
    loadNamespaces(ns, callback) {
      const deferred = defer();
      if (!this.options.ns) {
        if (callback) callback();
        return Promise.resolve();
      }
      if (isString(ns)) ns = [ns];
      ns.forEach((n) => {
        if (this.options.ns.indexOf(n) < 0) this.options.ns.push(n);
      });
      this.loadResources((err) => {
        deferred.resolve();
        if (callback) callback(err);
      });
      return deferred;
    }
    loadLanguages(lngs, callback) {
      const deferred = defer();
      if (isString(lngs)) lngs = [lngs];
      const preloaded = this.options.preload || [];
      const newLngs = lngs.filter((lng) => preloaded.indexOf(lng) < 0 && this.services.languageUtils.isSupportedCode(lng));
      if (!newLngs.length) {
        if (callback) callback();
        return Promise.resolve();
      }
      this.options.preload = preloaded.concat(newLngs);
      this.loadResources((err) => {
        deferred.resolve();
        if (callback) callback(err);
      });
      return deferred;
    }
    dir(lng) {
      if (!lng) lng = this.resolvedLanguage || (this.languages?.length > 0 ? this.languages[0] : this.language);
      if (!lng) return "rtl";
      try {
        const l = new Intl.Locale(lng);
        if (l && l.getTextInfo) {
          const ti = l.getTextInfo();
          if (ti && ti.direction) return ti.direction;
        }
      } catch (e) {
      }
      const rtlLngs = ["ar", "shu", "sqr", "ssh", "xaa", "yhd", "yud", "aao", "abh", "abv", "acm", "acq", "acw", "acx", "acy", "adf", "ads", "aeb", "aec", "afb", "ajp", "apc", "apd", "arb", "arq", "ars", "ary", "arz", "auz", "avl", "ayh", "ayl", "ayn", "ayp", "bbz", "pga", "he", "iw", "ps", "pbt", "pbu", "pst", "prp", "prd", "ug", "ur", "ydd", "yds", "yih", "ji", "yi", "hbo", "men", "xmn", "fa", "jpr", "peo", "pes", "prs", "dv", "sam", "ckb"];
      const languageUtils = this.services?.languageUtils || new LanguageUtil(get());
      if (lng.toLowerCase().indexOf("-latn") > 1) return "ltr";
      return rtlLngs.indexOf(languageUtils.getLanguagePartFromCode(lng)) > -1 || lng.toLowerCase().indexOf("-arab") > 1 ? "rtl" : "ltr";
    }
    static createInstance(options = {}, callback) {
      const instance2 = new _I18n(options, callback);
      instance2.createInstance = _I18n.createInstance;
      return instance2;
    }
    cloneInstance(options = {}, callback = noop) {
      const forkResourceStore = options.forkResourceStore;
      if (forkResourceStore) delete options.forkResourceStore;
      const mergedOptions = {
        ...this.options,
        ...options,
        ...{
          isClone: true
        }
      };
      const clone = new _I18n(mergedOptions);
      if (options.debug !== void 0 || options.prefix !== void 0) {
        clone.logger = clone.logger.clone(options);
      }
      const membersToCopy = ["store", "services", "language"];
      membersToCopy.forEach((m) => {
        clone[m] = this[m];
      });
      clone.services = {
        ...this.services
      };
      clone.services.utils = {
        hasLoadedNamespace: clone.hasLoadedNamespace.bind(clone)
      };
      if (forkResourceStore) {
        const clonedData = Object.keys(this.store.data).reduce((prev, l) => {
          prev[l] = {
            ...this.store.data[l]
          };
          prev[l] = Object.keys(prev[l]).reduce((acc, n) => {
            acc[n] = {
              ...prev[l][n]
            };
            return acc;
          }, prev[l]);
          return prev;
        }, {});
        clone.store = new ResourceStore(clonedData, mergedOptions);
        clone.services.resourceStore = clone.store;
      }
      if (options.interpolation) {
        const defOpts = get();
        const mergedInterpolation = {
          ...defOpts.interpolation,
          ...this.options.interpolation,
          ...options.interpolation
        };
        const mergedForInterpolator = {
          ...mergedOptions,
          interpolation: mergedInterpolation
        };
        clone.services.interpolator = new Interpolator(mergedForInterpolator);
      }
      clone.translator = new Translator(clone.services, mergedOptions);
      clone.translator.on("*", (event, ...args) => {
        clone.emit(event, ...args);
      });
      clone.init(mergedOptions, callback);
      clone.translator.options = mergedOptions;
      clone.translator.backendConnector.services.utils = {
        hasLoadedNamespace: clone.hasLoadedNamespace.bind(clone)
      };
      return clone;
    }
    toJSON() {
      return {
        options: this.options,
        store: this.store,
        language: this.language,
        languages: this.languages,
        resolvedLanguage: this.resolvedLanguage
      };
    }
  };
  var instance = I18n.createInstance();
  var createInstance = instance.createInstance;
  var dir = instance.dir;
  var init = instance.init;
  var loadResources = instance.loadResources;
  var reloadResources = instance.reloadResources;
  var use = instance.use;
  var changeLanguage = instance.changeLanguage;
  var getFixedT = instance.getFixedT;
  var t = instance.t;
  var exists = instance.exists;
  var setDefaultNamespace = instance.setDefaultNamespace;
  var hasLoadedNamespace = instance.hasLoadedNamespace;
  var loadNamespaces = instance.loadNamespaces;
  var loadLanguages = instance.loadLanguages;

  // vos.Tendril/src/types/dashboard.ts
  var DASHBOARD_SPECIFICATION_PROPERTY = "specification";
  var SCOPE_REFERENCE = "$scope";
  var IS_PREDICATE = "is";
  var UTC_OFFSET_PROPERTY = "utcOffsetSeconds";
  var OVERLAY_DRAWINGS = ["classTint", "bearingLines", "leaningDrops", "arcDisc"];

  // vos.Tendril/src/types/vos.ts
  var DECLARED_WRITE_KINDS = ["FactOnly", "ObservationOnly"];
  var ORIGIN_KINDS = ["stated", "measured", "assumed", "unknown"];

  // vos.Tendril/src/utils/precedenceOrder.ts
  function inPrecedenceOrder(a, b) {
    return a < b ? -1 : a > b ? 1 : 0;
  }

  // vos.Tendril/src/utils/propertyMapper.ts
  function isDeclaredWriteKind(value) {
    return DECLARED_WRITE_KINDS.includes(value);
  }
  function unwrapPropertyValue(v) {
    if (v !== null && typeof v === "object" && "value" in v) {
      return v.value;
    }
    return v;
  }
  function declaredWriteKinds(props) {
    if (!props) return void 0;
    const kinds = {};
    for (const [key, value] of Object.entries(props)) {
      if (value === null || typeof value !== "object") continue;
      const declared = value.writeKind;
      if (isDeclaredWriteKind(declared)) kinds[key] = declared;
    }
    return Object.keys(kinds).length ? kinds : void 0;
  }
  function declaredTypes(props) {
    if (!props) return void 0;
    const types = {};
    for (const [key, value] of Object.entries(props)) {
      if (value === null || typeof value !== "object") continue;
      const declared = value.typeInfo;
      if (typeof declared === "string") types[key] = declared;
    }
    return Object.keys(types).length ? types : void 0;
  }
  function unwrapProperties(props) {
    if (!props) return {};
    const result = {};
    for (const [key, value] of Object.entries(props)) {
      result[key] = unwrapPropertyValue(value);
    }
    return result;
  }
  function unwrapInheritedPropertySet(ips) {
    if (!ips) return void 0;
    const result = {};
    for (const [key, set] of Object.entries(ips)) {
      result[key] = {
        ...set,
        Properties: unwrapProperties(set.Properties),
        PropertyWriteKinds: declaredWriteKinds(set.Properties),
        PropertyTypes: declaredTypes(set.Properties),
        Inherited: unwrapInheritedPropertySet(set.Inherited)
      };
    }
    return result;
  }
  function unwrapThing(thing) {
    return {
      ...thing,
      Properties: unwrapProperties(thing.Properties),
      PropertyWriteKinds: declaredWriteKinds(thing.Properties),
      PropertyTypes: declaredTypes(thing.Properties),
      InheritedOverrides: unwrapInheritedPropertySet(thing.InheritedOverrides)
    };
  }
  var NO_SOURCES = /* @__PURE__ */ new Map();
  var OneSource = class {
    source;
    value;
    holder;
    constructor(source, value, holder) {
      this.source = source;
      this.value = value;
      this.holder = holder;
    }
    get size() {
      return 1;
    }
    get(source) {
      return source === this.source ? this : void 0;
    }
    has(source) {
      return source === this.source;
    }
    keys() {
      return [this.source].values();
    }
    values() {
      return [this].values();
    }
    [Symbol.iterator]() {
      return [[this.source, this]].values();
    }
  };
  function oneSource(source, entry) {
    return entry instanceof OneSource && entry.source === source ? entry : new OneSource(source, entry.value, entry.holder);
  }
  function perModelCache() {
    const cache = /* @__PURE__ */ new WeakMap();
    return (lookup, thing, compute) => {
      let perModel = cache.get(lookup);
      if (!perModel) {
        perModel = /* @__PURE__ */ new WeakMap();
        cache.set(lookup, perModel);
      }
      const found = perModel.get(thing);
      if (found !== void 0 || perModel.has(thing)) return found;
      const answer = compute();
      perModel.set(thing, answer);
      return answer;
    };
  }
  var sourcedCache = perModelCache();
  var effectiveCache = perModelCache();
  var byReferenceCache = perModelCache();
  var lookupsTold = /* @__PURE__ */ new WeakMap();
  function tellOfPropertiesLookedUp(lookup, told) {
    lookupsTold.set(lookup, told);
  }
  function tellOf(name, thing, lookup) {
    if (thing.Id !== void 0) lookupsTold.get(lookup)?.lookedUp(thing.Id, name);
  }
  function tellingOfEachName(view, thing, lookup) {
    if (!lookupsTold.has(lookup)) return view;
    const tell = (name) => {
      if (typeof name === "string") tellOf(name, thing, lookup);
    };
    return new Proxy(view, {
      get(held2, name) {
        tell(name);
        return Reflect.get(held2, name);
      },
      has(held2, name) {
        tell(name);
        return Reflect.has(held2, name);
      },
      getOwnPropertyDescriptor(held2, name) {
        tell(name);
        return Reflect.getOwnPropertyDescriptor(held2, name);
      }
    });
  }
  function propertyReference(reference) {
    const path = /^\{([^}]+)\}\.(.+)$/.exec(reference);
    return path ? { source: path[1], name: path[2] } : { name: reference };
  }
  function fullPath(source, name) {
    return `{${source}}.${name}`;
  }
  function collectOverrides(sets, merged) {
    eachOverrideSet(sets, (set) => Object.assign(merged, set.Properties));
  }
  function eachOverrideSet(sets, visit) {
    if (!sets) return;
    const ordered = Object.values(sets).sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName));
    for (const set of ordered) {
      eachOverrideSet(set.Inherited, visit);
      visit(set);
    }
  }
  function statedProperties(thing) {
    const stated = {};
    collectOverrides(thing.InheritedOverrides, stated);
    Object.assign(stated, thing.Properties);
    return stated;
  }
  function effectiveProperties(thing, lookup) {
    return tellingOfEachName(effectiveWith(thing, lookup, /* @__PURE__ */ new Set()), thing, lookup);
  }
  function effectiveWith(thing, lookup, visiting) {
    return effectiveCache(lookup, thing, () => {
      const parents = parentsOf(thing, lookup);
      if (!parents && !thing.InheritedOverrides) return Object.freeze({ ...thing.Properties });
      const kind = theOneKindItAgreesWith(thing, parents, lookup, visiting);
      if (kind) {
        const view2 = { ...kind.view };
        putStored(view2, thing);
        return Object.freeze(Object.assign(view2, thing.Properties));
      }
      const view = {};
      for (const [name, sources] of sourcedValues(thing, lookup, visiting)) {
        if (sources.size === 1) view[name] = sources.values().next().value.value;
      }
      return Object.freeze(Object.assign(view, thing.Properties));
    });
  }
  var whatTheKindGivesCache = perModelCache();
  function parentsOf(thing, lookup) {
    const parents = thing.Id ? lookup.isParents.get(thing.Id) : void 0;
    return parents?.length ? parents : void 0;
  }
  function theOneKindItAgreesWith(thing, parents, lookup, visiting) {
    if (parents?.length !== 1) return void 0;
    const kind = lookup.byId.get(parents[0]);
    if (!kind || visiting.has(kind.Id)) return void 0;
    const given = whatTheKindGivesCache(lookup, kind, () => whatTheKindGives(kind, thing.Id, lookup, visiting));
    if (!given) return void 0;
    if (thing.InheritedOverrides) {
      for (const set of Object.values(thing.InheritedOverrides)) {
        if (set.Inherited && Object.keys(set.Inherited).length > 0) return void 0;
        for (const name in set.Properties) if (!given.sources.get(name)?.has(set.SourceId)) return void 0;
      }
    }
    return given;
  }
  function whatTheKindGives(kind, member, lookup, visiting) {
    const sources = sourcedValues(kind, lookup, visiting);
    for (const held2 of sources.values()) if (held2.size !== 1) return null;
    visiting.add(member);
    const view = effectiveWith(kind, lookup, visiting);
    visiting.delete(member);
    const paths = [...sources].map(([name, held2]) => {
      const [source, { value }] = held2[Symbol.iterator]().next().value;
      return [fullPath(source, name), name, value];
    });
    return { view, sources, paths };
  }
  function putStored(view, thing) {
    if (!thing.InheritedOverrides) return;
    const sets = Object.values(thing.InheritedOverrides);
    if (sets.length > 1) sets.sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName));
    for (const set of sets) Object.assign(view, set.Properties);
  }
  function propertiesByReference(thing, lookup) {
    const row = everyValueByReference(thing, lookup);
    if (thing.Id !== void 0) {
      lookupsTold.get(lookup)?.madeARow(thing.Id, new Set(Object.keys(row).map((reference) => propertyReference(reference).name)));
    }
    return row;
  }
  function everyValueByReference(thing, lookup) {
    return byReferenceCache(lookup, thing, () => {
      const view = { ...effectiveWith(thing, lookup, /* @__PURE__ */ new Set()) };
      const parents = parentsOf(thing, lookup);
      if (!parents && !thing.InheritedOverrides) return Object.freeze(view);
      const kind = theOneKindItAgreesWith(thing, parents, lookup, /* @__PURE__ */ new Set());
      if (kind) {
        const stored = {};
        putStored(stored, thing);
        const own = thing.Properties ?? {};
        for (const [path, name, value] of kind.paths) {
          view[path] = Object.hasOwn(stored, name) ? stored[name] : Object.hasOwn(own, name) ? own[name] : value;
        }
        return Object.freeze(view);
      }
      for (const [name, sources] of sourcedValues(thing, lookup, /* @__PURE__ */ new Set())) {
        for (const [source, { value }] of sources) if (source !== thing.Id) view[fullPath(source, name)] = value;
      }
      return Object.freeze(view);
    });
  }
  function propertyValue(thing, reference, lookup) {
    const { source, name } = propertyReference(reference);
    if (source === void 0) return effectiveProperties(thing, lookup)[name];
    return sourcedValue(thing, source, name, lookup)?.value;
  }
  function sourcedValue(thing, source, name, lookup) {
    tellOf(name, thing, lookup);
    return sourcedValues(thing, lookup, /* @__PURE__ */ new Set()).get(name)?.get(source);
  }
  function sourcesOf(thing, name, lookup) {
    tellOf(name, thing, lookup);
    return [...sourcedValues(thing, lookup, /* @__PURE__ */ new Set()).get(name)?.keys() ?? []].sort();
  }
  function pathsOfName(thing, name, lookup) {
    tellOf(name, thing, lookup);
    if (Object.hasOwn(thing.Properties ?? {}, name)) return [];
    return sourcesOf(thing, name, lookup).map((source) => fullPath(source, name));
  }
  function readsAsAmbiguous(thing, name, lookup) {
    return pathsOfName(thing, name, lookup).length > 1;
  }
  function sourcedValues(thing, lookup, visiting) {
    return sourcedCache(lookup, thing, () => {
      let merged;
      let shared = NO_SOURCES;
      const owned = /* @__PURE__ */ new Set();
      const writable = () => merged ??= new Map(shared);
      const set = (name, source, entry) => {
        const all = writable();
        const held2 = all.get(name);
        if (!held2 || held2.size === 1 && held2.has(source)) {
          all.set(name, oneSource(source, entry));
          owned.add(name);
          return;
        }
        if (!owned.has(name) || held2 instanceof OneSource) {
          all.set(name, new Map(held2));
          owned.add(name);
        }
        all.get(name).set(source, entry);
      };
      let parents = 0;
      foldInAncestors(thing, lookup, visiting, (parent) => {
        const inherited = sourcedValues(parent, lookup, visiting);
        if (parents++ === 0) {
          shared = inherited;
          return;
        }
        for (const [name, sources] of inherited) {
          const held2 = (merged ?? shared).get(name);
          if (!held2) writable().set(name, sources);
          else for (const [source, entry] of sources) if (held2.get(source) !== entry) set(name, source, entry);
        }
      });
      for (const [name, value] of Object.entries(thing.Properties ?? {})) {
        const inherited = (merged ?? shared).get(name);
        if (!inherited) {
          writable().set(name, new OneSource(thing.Id ?? "", value, thing));
          owned.add(name);
        } else if (inherited.size === 1) set(name, inherited.keys().next().value, { value, holder: thing });
      }
      if (thing.InheritedOverrides) {
        for (const [name, sources] of storedValues(thing.InheritedOverrides)) {
          for (const [source, value] of sources) set(name, source, { value, holder: thing });
        }
      }
      return merged ?? shared;
    });
  }
  function storedValues(sets) {
    const stored = /* @__PURE__ */ new Map();
    if (!sets) return stored;
    for (const set of Object.values(sets).sort((a, b) => inPrecedenceOrder(a.SourceName, b.SourceName))) {
      const farther = storedValues(set.Inherited);
      for (const [name, value] of Object.entries(set.Properties ?? {})) {
        const reached = farther.get(name);
        if (reached) for (const source of reached.keys()) reached.set(source, value);
        else farther.set(name, /* @__PURE__ */ new Map([[set.SourceId, value]]));
      }
      for (const [name, sources] of farther) {
        const held2 = stored.get(name);
        if (held2) for (const [source, value] of sources) held2.set(source, value);
        else stored.set(name, sources);
      }
    }
    return stored;
  }
  function effectivePropertyTypes(thing, lookup) {
    const types = resolveTypes(thing, lookup, /* @__PURE__ */ new Set());
    const known = Object.fromEntries(Object.entries(types).filter((entry) => entry[1] !== null));
    return tellingOfEachName(known, thing, lookup);
  }
  function resolveTypes(thing, lookup, visiting) {
    const merged = {};
    foldInAncestors(thing, lookup, visiting, (parent) => Object.assign(merged, resolveTypes(parent, lookup, visiting)));
    eachOverrideSet(thing.InheritedOverrides, (set) => takeTypesOf(set, merged));
    takeTypesOf(thing, merged);
    return merged;
  }
  function takeTypesOf(layer, merged) {
    for (const name of Object.keys(layer.Properties)) merged[name] = layer.PropertyTypes?.[name] ?? null;
  }
  function foldInAncestors(thing, lookup, visiting, fold) {
    const parents = (thing.Id ? lookup.isParents.get(thing.Id) ?? [] : []).map((id) => lookup.byId.get(id)).filter((p) => !!p && !visiting.has(p.Id)).sort((a, b) => inPrecedenceOrder(a.Name, b.Name));
    if (!parents.length || !thing.Id) return;
    visiting.add(thing.Id);
    for (const parent of parents) fold(parent);
    visiting.delete(thing.Id);
  }
  function effectiveDerivedDefinitions(thing, lookup) {
    return tellingOfEachName(resolveDefinitions(thing, lookup, /* @__PURE__ */ new Set()), thing, lookup);
  }
  function resolveDefinitions(thing, lookup, visiting) {
    const merged = {};
    foldInAncestors(
      thing,
      lookup,
      visiting,
      (parent) => Object.assign(merged, resolveDefinitions(parent, lookup, visiting))
    );
    Object.assign(merged, thing.DerivedProperties);
    return merged;
  }
  function unwrapRelationship(relationship) {
    return {
      ...relationship,
      Properties: unwrapProperties(relationship.Properties),
      PropertyWriteKinds: declaredWriteKinds(relationship.Properties),
      PropertyTypes: declaredTypes(relationship.Properties)
    };
  }

  // vos.Tendril/src/utils/propertyOrigin.ts
  var UNKNOWN = { origin: "unknown", assumedFrom: null };
  function valueOrigin(thing, property, lookup) {
    const { source, name } = propertyReference(property);
    if (source !== void 0) return originThrough(thing, source, name, lookup);
    if (readsAsAmbiguous(thing, name, lookup)) return UNKNOWN;
    const holder = statedBy(thing, name, lookup, /* @__PURE__ */ new Set());
    if (!holder) return UNKNOWN;
    if (holder !== thing) return { origin: "assumed", assumedFrom: holder.Name };
    return heldItself(declaredWriteKind(thing, name, lookup, /* @__PURE__ */ new Set()));
  }
  function originThrough(thing, source, name, lookup) {
    const sourced = sourcedValue(thing, source, name, lookup);
    if (sourced?.value == null) return UNKNOWN;
    if (sourced.holder !== thing) return { origin: "assumed", assumedFrom: sourced.holder.Name };
    const kind = lookup.byId.get(source);
    return heldItself(storedWriteKind(thing, name) ?? (kind ? declaredWriteKind(kind, name, lookup, /* @__PURE__ */ new Set()) : void 0));
  }
  function heldItself(writeKind) {
    switch (writeKind) {
      case "FactOnly":
        return { origin: "stated", assumedFrom: null };
      case "ObservationOnly":
        return { origin: "measured", assumedFrom: null };
      default:
        return UNKNOWN;
    }
  }
  function resolvedWriteKind(thing, property, lookup) {
    const holder = holderOfName(thing, property, lookup, /* @__PURE__ */ new Set());
    return holder ? storedWriteKind(holder, property) : void 0;
  }
  function holderOfName(thing, property, lookup, visiting) {
    if (holdsName(thing, property)) return thing;
    if (visiting.has(thing.Id)) return null;
    visiting.add(thing.Id);
    for (const parent of ancestorsInPrecedenceOrder(thing, lookup)) {
      const holder = holderOfName(parent, property, lookup, visiting);
      if (holder) return holder;
    }
    return null;
  }
  function holdsName(thing, property) {
    return Object.hasOwn(thing.Properties ?? {}, property) || firstInStoredSets(thing.InheritedOverrides, (set) => Object.hasOwn(set.Properties ?? {}, property) ? true : void 0) === true;
  }
  function statedBy(thing, property, lookup, visiting) {
    if (storedValue(thing, property) != null) return thing;
    if (visiting.has(thing.Id)) return null;
    visiting.add(thing.Id);
    for (const parent of ancestorsInPrecedenceOrder(thing, lookup)) {
      const supplied = statedBy(parent, property, lookup, visiting);
      if (supplied) return supplied;
    }
    return null;
  }
  function declaredWriteKind(thing, property, lookup, visiting) {
    const here = storedWriteKind(thing, property);
    if (here) return here;
    if (visiting.has(thing.Id)) return void 0;
    visiting.add(thing.Id);
    for (const parent of ancestorsInPrecedenceOrder(thing, lookup)) {
      const declared = declaredWriteKind(parent, property, lookup, visiting);
      if (declared) return declared;
    }
    return void 0;
  }
  function ancestorsInPrecedenceOrder(thing, lookup) {
    return (lookup.isParents.get(thing.Id) ?? []).map((id) => lookup.byId.get(id)).filter((parent) => !!parent).sort((a, b) => inPrecedenceOrder(b.Name, a.Name));
  }
  function storedValue(thing, property) {
    const own = thing.Properties?.[property];
    if (own != null) return own;
    return firstInStoredSets(thing.InheritedOverrides, (set) => set.Properties?.[property]);
  }
  function storedWriteKind(thing, property) {
    return thing.PropertyWriteKinds?.[property] ?? firstInStoredSets(thing.InheritedOverrides, (set) => set.PropertyWriteKinds?.[property]);
  }
  function firstInStoredSets(sets, read) {
    for (const set of Object.values(sets ?? {})) {
      const answer = read(set);
      if (answer != null) return answer;
      const nested = firstInStoredSets(set.Inherited, read);
      if (nested != null) return nested;
    }
    return void 0;
  }

  // vos.Tendril/src/utils/rangeHelpers.ts
  function findRange(name, data) {
    const own = data.OwnRanges.find((r) => r.Name === name);
    if (own) return own;
    function walk(sets) {
      for (const s of sets) {
        const found = s.Ranges.find((r) => r.Name === name);
        if (found) return found;
        const nested = walk(s.Inherited);
        if (nested) return nested;
      }
      return void 0;
    }
    return walk(data.InheritedRanges);
  }

  // vos.Tendril/src/i18n/designFindingWords.ts
  var DESIGN_FINDING_WORDS = {
    en: {
      namesAnUnknownKind: "Names the kind “{{named}}”, which the model does not declare.",
      namesAnUnknownPredicate: "Names the link “{{named}}”, which the model holds no relationship under.",
      namesAnUnknownState: "Reads the state “{{named}}”, which the kind does not derive.",
      namesAnUnknownProperty: "Reads the property “{{named}}”, which the kind does not declare.",
      propertyTwoKindsDeclare: "Reads “{{named}}” by its name alone, which two kinds declare, so a Thing with no value of its own shows none. Choose the kind it comes from.",
      sortKeyNoColumnCarries: "Sorts by “{{named}}”, which no column carries.",
      searchKeyNoRowCarries: "Searches on “{{named}}”, which no row carries.",
      tableWithoutARowCap: "A table states no row cap, so it does not decide its height.",
      pageWithoutAnIcon: "The page names no icon.",
      iconAlreadyTaken: "The icon “{{named}}” is one another page already asks for.",
      nameCarriesDashboard: "The name “{{named}}” carries the word the navigation drops.",
      comparedPropertyIsNotANumber: "Compares on “{{named}}”, which is not a number; a compared property is asked only for numbers.",
      columnOnAnUnboundedValue: "A column on “{{named}}”, a value the model puts no bound on, decides the page’s width.",
      stateBindingWithoutScope: "A state count or list on a comparing page names no scope, so the switcher cannot narrow it.",
      widgetBoundToNothing: "A widget is bound to nothing and draws a placeholder.",
      mapReadsAChartShape: "A map reads “{{named}}”, a shape in a chart’s units, which has no place on the ground.",
      mapOutlineIsNotAValue: "A map’s outline is not read as a value, so no border is drawn; a map draws a shape only from a value.",
      mapEntryNamesAnUnknownGroup: "Something on a map belongs to the group “{{named}}”, which the map does not list, so nothing switches it on or off.",
      entrancesInAMapGroup: "A map puts the entrances in a group, but they are always drawn, because a person marks them there.",
      gridOverTheMostAMapDraws: "A Thing of this kind holds a grid of {{named}} cells, more than a grid map draws, so the map shows a note instead of its cells.",
      nameOrTitleHeldByAPage: "The page “{{named}}” already carries this name or title.",
      replacesAPageTheSeedPublished: "The page “{{named}}” is the seed’s and is not replaced; publish under a new name.",
      overlayNamesAnUnknownDrawing: "Lists the drawing “{{named}}”, which an overlay map does not draw.",
      writesAFieldItDoesNotAsk: "Writes the field “{{named}}”, which it does not ask for.",
      comparesWithoutALabel: "The page compares Things but gives them no label.",
      comparesWithoutAKind: "The page compares Things but names no kind to choose from."
    },
    de: {
      namesAnUnknownKind: "Benennt die Art „{{named}}“, die das Modell nicht erklärt.",
      namesAnUnknownPredicate: "Benennt die Verbindung „{{named}}“, unter der das Modell keine Beziehung hält.",
      namesAnUnknownState: "Liest den Zustand „{{named}}“, den die Art nicht ableitet.",
      namesAnUnknownProperty: "Liest die Eigenschaft „{{named}}“, die die Art nicht erklärt.",
      propertyTwoKindsDeclare: "Liest „{{named}}“ nur über den Namen, den zwei Arten erklären, daher zeigt ein Ding ohne eigenen Wert keinen. Wählen Sie die Art, von der er kommt.",
      sortKeyNoColumnCarries: "Sortiert nach „{{named}}“, was keine Spalte trägt.",
      searchKeyNoRowCarries: "Durchsucht nach „{{named}}“, was keine Zeile trägt.",
      tableWithoutARowCap: "Eine Tabelle nennt keine Zeilenobergrenze und legt daher ihre Höhe nicht fest.",
      pageWithoutAnIcon: "Die Seite nennt kein Symbol.",
      iconAlreadyTaken: "Das Symbol „{{named}}“ wird bereits von einer anderen Seite verlangt.",
      nameCarriesDashboard: "Der Name „{{named}}“ trägt das Wort, das die Navigation weglässt.",
      comparedPropertyIsNotANumber: "Vergleicht nach „{{named}}“, das keine Zahl ist; eine verglichene Eigenschaft wird nur nach Zahlen gefragt.",
      columnOnAnUnboundedValue: "Eine Spalte auf „{{named}}“, einem Wert ohne Grenze im Modell, bestimmt die Seitenbreite.",
      stateBindingWithoutScope: "Eine Zustandszählung oder -liste auf einer vergleichenden Seite nennt keinen Bereich, daher kann der Umschalter sie nicht eingrenzen.",
      widgetBoundToNothing: "Ein Widget ist an nichts gebunden und zeichnet einen Platzhalter.",
      mapReadsAChartShape: "Eine Karte liest „{{named}}“, eine Form in Diagrammeinheiten, die keinen Ort auf dem Boden hat.",
      mapOutlineIsNotAValue: "Der Umriss einer Karte wird nicht als Wert gelesen, daher wird kein Rand gezeichnet; eine Karte zeichnet eine Form nur aus einem Wert.",
      mapEntryNamesAnUnknownGroup: "Etwas auf einer Karte gehört zur Gruppe „{{named}}“, die die Karte nicht aufführt, daher lässt es sich nicht ein- oder ausschalten.",
      entrancesInAMapGroup: "Eine Karte ordnet die Eingänge einer Gruppe zu, aber sie werden immer gezeichnet, weil eine Person sie dort markiert.",
      gridOverTheMostAMapDraws: "Ein Ding dieser Art hat ein Raster mit {{named}} Zellen, mehr als eine Rasterkarte zeichnet, daher zeigt die Karte statt der Zellen einen Hinweis.",
      nameOrTitleHeldByAPage: "Die Seite „{{named}}“ trägt diesen Namen oder Titel bereits.",
      replacesAPageTheSeedPublished: "Die Seite „{{named}}“ stammt aus dem Seed und wird nicht ersetzt; unter einem neuen Namen veröffentlichen.",
      overlayNamesAnUnknownDrawing: "Nennt die Zeichnung „{{named}}“, die eine Überlagerungskarte nicht zeichnet.",
      writesAFieldItDoesNotAsk: "Schreibt das Feld „{{named}}“, nach dem es nicht fragt.",
      comparesWithoutALabel: "Die Seite vergleicht Dinge, gibt ihnen aber keine Bezeichnung.",
      comparesWithoutAKind: "Die Seite vergleicht Dinge, nennt aber keine Art zur Auswahl."
    },
    es: {
      namesAnUnknownKind: "Nombra el tipo «{{named}}», que el modelo no declara.",
      namesAnUnknownPredicate: "Nombra el enlace «{{named}}», bajo el que el modelo no tiene ninguna relación.",
      namesAnUnknownState: "Lee el estado «{{named}}», que el tipo no deriva.",
      namesAnUnknownProperty: "Lee la propiedad «{{named}}», que el tipo no declara.",
      propertyTwoKindsDeclare: "Lee «{{named}}» solo por su nombre, que declaran dos tipos, así que una cosa sin valor propio no muestra ninguno. Elija el tipo del que viene.",
      sortKeyNoColumnCarries: "Ordena por «{{named}}», que ninguna columna lleva.",
      searchKeyNoRowCarries: "Busca en «{{named}}», que ninguna fila lleva.",
      tableWithoutARowCap: "Una tabla no indica un límite de filas, así que no decide su altura.",
      pageWithoutAnIcon: "La página no nombra ningún icono.",
      iconAlreadyTaken: "El icono «{{named}}» ya lo pide otra página.",
      nameCarriesDashboard: "El nombre «{{named}}» lleva la palabra que la navegación omite.",
      comparedPropertyIsNotANumber: "Compara por «{{named}}», que no es un número; a una propiedad comparada solo se le piden números.",
      columnOnAnUnboundedValue: "Una columna sobre «{{named}}», un valor sin límite en el modelo, decide el ancho de la página.",
      stateBindingWithoutScope: "Un recuento o lista de estado en una página comparativa no nombra ningún ámbito, así que el selector no puede acotarlo.",
      widgetBoundToNothing: "Un widget no está vinculado a nada y dibuja un marcador.",
      mapReadsAChartShape: "Un mapa lee «{{named}}», una forma en unidades del gráfico, que no tiene lugar sobre el terreno.",
      mapOutlineIsNotAValue: "El contorno de un mapa no se lee como un valor, así que no se dibuja ningún borde; un mapa dibuja una forma solo a partir de un valor.",
      mapEntryNamesAnUnknownGroup: "Algo en un mapa pertenece al grupo «{{named}}», que el mapa no enumera, así que nada lo activa ni lo desactiva.",
      entrancesInAMapGroup: "Un mapa pone las entradas en un grupo, pero siempre se dibujan, porque una persona las marca allí.",
      gridOverTheMostAMapDraws: "Una Cosa de este tipo tiene una cuadrícula de {{named}} celdas, más de las que dibuja un mapa de cuadrícula, así que el mapa muestra una nota en lugar de sus celdas.",
      nameOrTitleHeldByAPage: "La página «{{named}}» ya lleva este nombre o título.",
      replacesAPageTheSeedPublished: "La página «{{named}}» es de la semilla y no se reemplaza; publique con otro nombre.",
      overlayNamesAnUnknownDrawing: "Nombra el dibujo «{{named}}», que un mapa superpuesto no dibuja.",
      writesAFieldItDoesNotAsk: "Escribe el campo «{{named}}», que no pide.",
      comparesWithoutALabel: "La página compara cosas, pero no les da ninguna etiqueta.",
      comparesWithoutAKind: "La página compara cosas, pero no nombra ningún tipo del que elegir."
    },
    fr: {
      namesAnUnknownKind: "Nomme le type « {{named}} », que le modèle ne déclare pas.",
      namesAnUnknownPredicate: "Nomme le lien « {{named}} », sous lequel le modèle ne tient aucune relation.",
      namesAnUnknownState: "Lit l’état « {{named}} », que le type ne dérive pas.",
      namesAnUnknownProperty: "Lit la propriété « {{named}} », que le type ne déclare pas.",
      propertyTwoKindsDeclare: "Lit « {{named}} » par son seul nom, que deux types déclarent, donc une chose sans valeur propre n’en montre aucune. Choisissez le type dont elle vient.",
      sortKeyNoColumnCarries: "Trie par « {{named}} », qu’aucune colonne ne porte.",
      searchKeyNoRowCarries: "Recherche sur « {{named}} », qu’aucune ligne ne porte.",
      tableWithoutARowCap: "Un tableau ne fixe aucun plafond de lignes, il ne décide donc pas sa hauteur.",
      pageWithoutAnIcon: "La page ne nomme aucune icône.",
      iconAlreadyTaken: "L’icône « {{named}} » est déjà demandée par une autre page.",
      nameCarriesDashboard: "Le nom « {{named}} » porte le mot que la navigation omet.",
      comparedPropertyIsNotANumber: "Compare sur « {{named}} », qui n’est pas un nombre ; une propriété comparée n’est demandée qu’en nombres.",
      columnOnAnUnboundedValue: "Une colonne sur « {{named}} », une valeur sans borne dans le modèle, décide la largeur de la page.",
      stateBindingWithoutScope: "Un compte ou une liste d’état sur une page comparative ne nomme aucune portée, le sélecteur ne peut donc pas le restreindre.",
      widgetBoundToNothing: "Un widget n’est lié à rien et dessine un substitut.",
      mapReadsAChartShape: "Une carte lit « {{named}} », une forme en unités du graphique, qui n’a pas de place sur le terrain.",
      mapOutlineIsNotAValue: "Le contour d’une carte n’est pas lu comme une valeur, donc aucune bordure n’est tracée ; une carte ne trace une forme qu’à partir d’une valeur.",
      mapEntryNamesAnUnknownGroup: "Un élément d’une carte appartient au groupe « {{named}} », que la carte n’énumère pas, donc rien ne l’affiche ni ne le masque.",
      entrancesInAMapGroup: "Une carte place les entrées dans un groupe, mais elles sont toujours tracées, car une personne les y marque.",
      gridOverTheMostAMapDraws: "Une Chose de ce type tient une grille de {{named}} cellules, plus qu’une carte en grille n’en dessine, donc la carte affiche une note au lieu de ses cellules.",
      nameOrTitleHeldByAPage: "La page « {{named}} » porte déjà ce nom ou ce titre.",
      replacesAPageTheSeedPublished: "La page « {{named}} » vient de la graine et n’est pas remplacée ; publiez sous un nouveau nom.",
      overlayNamesAnUnknownDrawing: "Nomme le dessin « {{named}} », qu’une carte superposée ne dessine pas.",
      writesAFieldItDoesNotAsk: "Écrit le champ « {{named}} », qu’il ne demande pas.",
      comparesWithoutALabel: "La page compare des choses, mais ne leur donne aucun libellé.",
      comparesWithoutAKind: "La page compare des choses, mais ne nomme aucun type parmi lequel choisir."
    },
    it: {
      namesAnUnknownKind: "Nomina il tipo “{{named}}”, che il modello non dichiara.",
      namesAnUnknownPredicate: "Nomina il collegamento “{{named}}”, sotto cui il modello non ha alcuna relazione.",
      namesAnUnknownState: "Legge lo stato “{{named}}”, che il tipo non deriva.",
      namesAnUnknownProperty: "Legge la proprietà “{{named}}”, che il tipo non dichiara.",
      propertyTwoKindsDeclare: "Legge “{{named}}” solo per nome, che due tipi dichiarano, quindi una cosa senza un valore proprio non ne mostra nessuno. Scegli il tipo da cui viene.",
      sortKeyNoColumnCarries: "Ordina per “{{named}}”, che nessuna colonna porta.",
      searchKeyNoRowCarries: "Cerca su “{{named}}”, che nessuna riga porta.",
      tableWithoutARowCap: "Una tabella non indica un limite di righe, quindi non decide la propria altezza.",
      pageWithoutAnIcon: "La pagina non nomina alcuna icona.",
      iconAlreadyTaken: "L’icona “{{named}}” è già richiesta da un’altra pagina.",
      nameCarriesDashboard: "Il nome “{{named}}” porta la parola che la navigazione omette.",
      comparedPropertyIsNotANumber: "Confronta su “{{named}}”, che non è un numero; a una proprietà confrontata si chiedono solo numeri.",
      columnOnAnUnboundedValue: "Una colonna su “{{named}}”, un valore senza limite nel modello, decide la larghezza della pagina.",
      stateBindingWithoutScope: "Un conteggio o un elenco di stato su una pagina di confronto non nomina alcun ambito, quindi il selettore non può restringerlo.",
      widgetBoundToNothing: "Un widget non è legato a niente e disegna un segnaposto.",
      mapReadsAChartShape: "Una mappa legge “{{named}}”, una forma in unità del grafico, che non ha un posto sul terreno.",
      mapOutlineIsNotAValue: "Il contorno di una mappa non viene letto come valore, quindi non si disegna alcun bordo; una mappa disegna una forma solo da un valore.",
      mapEntryNamesAnUnknownGroup: "Un elemento di una mappa appartiene al gruppo “{{named}}”, che la mappa non elenca, quindi nulla lo attiva o lo disattiva.",
      entrancesInAMapGroup: "Una mappa mette gli ingressi in un gruppo, ma sono sempre disegnati, perché una persona li segna lì.",
      gridOverTheMostAMapDraws: "Una Cosa di questo tipo ha una griglia di {{named}} celle, più di quante ne disegni una mappa a griglia, quindi la mappa mostra una nota al posto delle celle.",
      nameOrTitleHeldByAPage: "La pagina “{{named}}” porta già questo nome o titolo.",
      replacesAPageTheSeedPublished: "La pagina “{{named}}” viene dal seme e non viene sostituita; pubblica con un nuovo nome.",
      overlayNamesAnUnknownDrawing: "Nomina il disegno “{{named}}”, che una mappa sovrapposta non disegna.",
      writesAFieldItDoesNotAsk: "Scrive il campo “{{named}}”, che non chiede.",
      comparesWithoutALabel: "La pagina confronta cose, ma non dà loro alcuna etichetta.",
      comparesWithoutAKind: "La pagina confronta cose, ma non nomina alcun tipo da cui scegliere."
    },
    nl: {
      namesAnUnknownKind: "Noemt de soort “{{named}}”, die het model niet verklaart.",
      namesAnUnknownPredicate: "Noemt de koppeling “{{named}}”, waaronder het model geen relatie heeft.",
      namesAnUnknownState: "Leest de toestand “{{named}}”, die de soort niet afleidt.",
      namesAnUnknownProperty: "Leest de eigenschap “{{named}}”, die de soort niet verklaart.",
      propertyTwoKindsDeclare: "Leest “{{named}}” alleen bij naam, die twee soorten verklaren, dus een ding zonder eigen waarde toont er geen. Kies de soort waar hij vandaan komt.",
      sortKeyNoColumnCarries: "Sorteert op “{{named}}”, dat geen kolom draagt.",
      searchKeyNoRowCarries: "Zoekt op “{{named}}”, dat geen rij draagt.",
      tableWithoutARowCap: "Een tabel noemt geen rijlimiet en bepaalt dus haar hoogte niet.",
      pageWithoutAnIcon: "De pagina noemt geen pictogram.",
      iconAlreadyTaken: "Het pictogram “{{named}}” wordt al door een andere pagina gevraagd.",
      nameCarriesDashboard: "De naam “{{named}}” draagt het woord dat de navigatie weglaat.",
      comparedPropertyIsNotANumber: "Vergelijkt op “{{named}}”, dat geen getal is; aan een vergeleken eigenschap worden alleen getallen gevraagd.",
      columnOnAnUnboundedValue: "Een kolom op “{{named}}”, een waarde zonder grens in het model, bepaalt de paginabreedte.",
      stateBindingWithoutScope: "Een toestandstelling of -lijst op een vergelijkende pagina noemt geen bereik, dus de schakelaar kan hem niet beperken.",
      widgetBoundToNothing: "Een widget is aan niets gebonden en tekent een tijdelijke aanduiding.",
      mapReadsAChartShape: "Een kaart leest “{{named}}”, een vorm in grafiekeenheden, die geen plaats op de grond heeft.",
      mapOutlineIsNotAValue: "De omtrek van een kaart wordt niet als waarde gelezen, dus er wordt geen rand getekend; een kaart tekent een vorm alleen uit een waarde.",
      mapEntryNamesAnUnknownGroup: "Iets op een kaart hoort bij de groep “{{named}}”, die de kaart niet noemt, dus niets zet het aan of uit.",
      entrancesInAMapGroup: "Een kaart zet de ingangen in een groep, maar ze worden altijd getekend, omdat een persoon ze daar markeert.",
      gridOverTheMostAMapDraws: "Een Ding van deze soort heeft een raster van {{named}} cellen, meer dan een rasterkaart tekent, dus de kaart toont een opmerking in plaats van de cellen.",
      nameOrTitleHeldByAPage: "De pagina “{{named}}” draagt deze naam of titel al.",
      replacesAPageTheSeedPublished: "De pagina “{{named}}” komt uit de seed en wordt niet vervangen; publiceer onder een nieuwe naam.",
      overlayNamesAnUnknownDrawing: "Noemt de tekening “{{named}}”, die een overlaykaart niet tekent.",
      writesAFieldItDoesNotAsk: "Schrijft het veld “{{named}}”, waar het niet om vraagt.",
      comparesWithoutALabel: "De pagina vergelijkt dingen, maar geeft ze geen label.",
      comparesWithoutAKind: "De pagina vergelijkt dingen, maar noemt geen soort om uit te kiezen."
    },
    ar: {
      namesAnUnknownKind: "يسمّي النوع «{{named}}» الذي لا يعلنه النموذج.",
      namesAnUnknownPredicate: "يسمّي الرابط «{{named}}» الذي لا يحمل النموذج أي علاقة تحته.",
      namesAnUnknownState: "يقرأ الحالة «{{named}}» التي لا يشتقها النوع.",
      namesAnUnknownProperty: "يقرأ الخاصية «{{named}}» التي لا يعلنها النوع.",
      propertyTwoKindsDeclare: "يقرأ «{{named}}» باسمه وحده، ويعلنه نوعان، فلا يظهر لشيء ليست له قيمة خاصة به أي قيمة. اختر النوع الذي يأتي منه.",
      sortKeyNoColumnCarries: "يرتب حسب «{{named}}» الذي لا يحمله أي عمود.",
      searchKeyNoRowCarries: "يبحث في «{{named}}» الذي لا يحمله أي صف.",
      tableWithoutARowCap: "لا يحدد الجدول سقفًا للصفوف، فلا يقرر ارتفاعه.",
      pageWithoutAnIcon: "لا تسمّي الصفحة أيقونة.",
      iconAlreadyTaken: "الأيقونة «{{named}}» تطلبها صفحة أخرى بالفعل.",
      nameCarriesDashboard: "يحمل الاسم «{{named}}» الكلمة التي يحذفها التنقل.",
      comparedPropertyIsNotANumber: "يقارن على «{{named}}» الذي ليس رقمًا؛ ولا يُطلب من خاصية مقارنة إلا الأرقام.",
      columnOnAnUnboundedValue: "عمود على «{{named}}»، وهي قيمة لا يحدّها النموذج، يقرر عرض الصفحة.",
      stateBindingWithoutScope: "عدّ حالة أو قائمة حالة في صفحة مقارنة لا تسمّي نطاقًا، فلا يمكن للمبدّل تضييقها.",
      widgetBoundToNothing: "عنصر غير مرتبط بشيء ويرسم عنصرًا نائبًا.",
      mapReadsAChartShape: "خريطة تقرأ «{{named}}»، وهو شكل بوحدات المخطط لا مكان له على الأرض.",
      mapOutlineIsNotAValue: "لا تُقرأ حدود الخريطة كقيمة، لذا لا يُرسم أي حد؛ الخريطة ترسم شكلًا فقط من قيمة.",
      mapEntryNamesAnUnknownGroup: "ينتمي عنصر على خريطة إلى المجموعة «{{named}}» التي لا تذكرها الخريطة، لذا لا شيء يُظهره أو يخفيه.",
      entrancesInAMapGroup: "تضع خريطة المداخل في مجموعة، لكنها تُرسم دائمًا لأن شخصًا يحددها عليها.",
      gridOverTheMostAMapDraws: "شيء من هذا النوع يحمل شبكة من {{named}} خلية، أكثر مما ترسمه الخريطة الشبكية، لذلك تعرض الخريطة ملاحظة بدلًا من خلاياها.",
      nameOrTitleHeldByAPage: "الصفحة «{{named}}» تحمل هذا الاسم أو العنوان بالفعل.",
      replacesAPageTheSeedPublished: "الصفحة «{{named}}» من البذرة ولا تُستبدل؛ انشر باسم جديد.",
      overlayNamesAnUnknownDrawing: "تذكر الرسم «{{named}}» الذي لا ترسمه خريطة التراكب.",
      writesAFieldItDoesNotAsk: "يكتب الحقل «{{named}}» الذي لا يسأل عنه.",
      comparesWithoutALabel: "تقارن الصفحة أشياء لكنها لا تعطيها أي تسمية.",
      comparesWithoutAKind: "تقارن الصفحة أشياء لكنها لا تسمّي نوعًا يُختار منه."
    }
  };

  // vos.Tendril/src/i18n/languages.ts
  var BASE_LANGUAGE = "en";
  function primarySubtag(tag) {
    return tag.split("-")[0]?.toLowerCase() ?? "";
  }
  var RIGHT_TO_LEFT_SUBTAGS = /* @__PURE__ */ new Set(["ar"]);
  function isRightToLeft(code) {
    return RIGHT_TO_LEFT_SUBTAGS.has(primarySubtag(code));
  }

  // vos.Tendril/src/i18n/words.ts
  var TENDRIL_NAMESPACE = "tendril";
  var en = {
    stateCountMissing: "The number of things in “{{state}}” could not be read.",
    showDecided: "Show decided",
    cancel: "Cancel",
    cannotRelate: "This page cannot relate a row along “{{predicate}}”.",
    rosterUnreadable: "The list to choose from could not be read.",
    cannotPress: "This page cannot send changes.",
    choiceNamesNothing: "This page holds no Thing “{{thing}}”, which this choice names.",
    chooseEachLine: "The project and the submission differ here. Choose one for each line, then send it again.",
    sideProject: "Project",
    sideSubmission: "Submission",
    noValue: "none",
    keptInTheProject: "The project’s own values were kept:",
    cannotReadChanges: "This page cannot read what changed.",
    changesUnreadable: "What changed could not be read.",
    changedSincePromotion: "Changed since the promotion of {{at}}:",
    changedSinceDecision: "Changed since the decision of {{at}}:",
    sameAsPromotion: "No input differs from the promotion of {{at}}.",
    sameAsDecision: "No input differs from the decision of {{at}}.",
    changedFromTo: "{{subject}}: {{earlier}} → {{now}}",
    earlierNotKnown: "earlier figure not known",
    nothingToChange: "Nothing new was filled in, so nothing was changed.",
    changedMeanwhile: "Somebody else changed this in the meantime, so nothing was saved. Check what it says now, then send your correction again.",
    designFinding: DESIGN_FINDING_WORDS.en
  };
  var TENDRIL_WORDS = {
    en,
    de: { stateCountMissing: "Die Anzahl der Dinge in „{{state}}“ konnte nicht gelesen werden.", showDecided: "Entschiedene zeigen", cancel: "Abbrechen", cannotRelate: "Diese Seite kann eine Zeile nicht über „{{predicate}}“ verknüpfen.", rosterUnreadable: "Die Liste zur Auswahl konnte nicht gelesen werden.", cannotPress: "Diese Seite kann keine Änderungen senden.", choiceNamesNothing: "Diese Seite enthält kein Ding „{{thing}}“, das diese Auswahl nennt.", chooseEachLine: "Projekt und Einreichung unterscheiden sich hier. Wählen Sie für jede Zeile eine Seite und senden Sie dann erneut.", sideProject: "Projekt", sideSubmission: "Einreichung", noValue: "kein Wert", keptInTheProject: "Die eigenen Werte des Projekts wurden beibehalten:", cannotReadChanges: "Diese Seite kann nicht lesen, was sich geändert hat.", changesUnreadable: "Was sich geändert hat, konnte nicht gelesen werden.", changedSincePromotion: "Geändert seit der Übernahme vom {{at}}:", changedSinceDecision: "Geändert seit der Entscheidung vom {{at}}:", sameAsPromotion: "Keine Eingabe weicht von der Übernahme vom {{at}} ab.", sameAsDecision: "Keine Eingabe weicht von der Entscheidung vom {{at}} ab.", changedFromTo: "{{subject}}: {{earlier}} → {{now}}", earlierNotKnown: "früherer Wert nicht bekannt", nothingToChange: "Es wurde nichts Neues ausgefüllt, daher wurde nichts geändert.", changedMeanwhile: "Jemand anderes hat dies inzwischen geändert, daher wurde nichts gespeichert. Prüfen Sie den jetzigen Stand und senden Sie Ihre Korrektur erneut.", designFinding: DESIGN_FINDING_WORDS.de },
    es: { stateCountMissing: "No se ha podido leer el número de cosas en «{{state}}».", showDecided: "Mostrar decididos", cancel: "Cancelar", cannotRelate: "Esta página no puede relacionar una fila mediante «{{predicate}}».", rosterUnreadable: "No se ha podido leer la lista para elegir.", cannotPress: "Esta página no puede enviar cambios.", choiceNamesNothing: "Esta página no contiene ninguna cosa «{{thing}}», que esta opción nombra.", chooseEachLine: "El proyecto y el envío difieren aquí. Elija uno para cada línea y vuelva a enviar.", sideProject: "Proyecto", sideSubmission: "Envío", noValue: "ninguno", keptInTheProject: "Se conservaron los valores propios del proyecto:", cannotReadChanges: "Esta página no puede leer lo que ha cambiado.", changesUnreadable: "No se ha podido leer lo que ha cambiado.", changedSincePromotion: "Cambios desde la promoción del {{at}}:", changedSinceDecision: "Cambios desde la decisión del {{at}}:", sameAsPromotion: "Ningún dato difiere de la promoción del {{at}}.", sameAsDecision: "Ningún dato difiere de la decisión del {{at}}.", changedFromTo: "{{subject}}: {{earlier}} → {{now}}", earlierNotKnown: "valor anterior desconocido", nothingToChange: "No se ha rellenado nada nuevo, así que no se ha cambiado nada.", changedMeanwhile: "Otra persona ha cambiado esto entretanto, así que no se ha guardado nada. Compruebe lo que figura ahora y vuelva a enviar su corrección.", designFinding: DESIGN_FINDING_WORDS.es },
    fr: { stateCountMissing: "Le nombre de choses dans « {{state}} » n’a pas pu être lu.", showDecided: "Afficher les décidés", cancel: "Annuler", cannotRelate: "Cette page ne peut pas relier une ligne par « {{predicate}} ».", rosterUnreadable: "La liste où choisir n’a pas pu être lue.", cannotPress: "Cette page ne peut pas envoyer de modifications.", choiceNamesNothing: "Cette page ne contient aucune chose « {{thing}} », que ce choix nomme.", chooseEachLine: "Le projet et la soumission diffèrent ici. Choisissez l’un des deux pour chaque ligne, puis envoyez à nouveau.", sideProject: "Projet", sideSubmission: "Soumission", noValue: "aucune valeur", keptInTheProject: "Les valeurs propres au projet ont été conservées :", cannotReadChanges: "Cette page ne peut pas lire ce qui a changé.", changesUnreadable: "Ce qui a changé n’a pas pu être lu.", changedSincePromotion: "Modifié depuis la promotion du {{at}} :", changedSinceDecision: "Modifié depuis la décision du {{at}} :", sameAsPromotion: "Aucune donnée ne diffère de la promotion du {{at}}.", sameAsDecision: "Aucune donnée ne diffère de la décision du {{at}}.", changedFromTo: "{{subject}} : {{earlier}} → {{now}}", earlierNotKnown: "valeur antérieure inconnue", nothingToChange: "Rien de nouveau n’a été saisi, donc rien n’a été modifié.", changedMeanwhile: "Quelqu’un d’autre a modifié ceci entre-temps, donc rien n’a été enregistré. Vérifiez ce qui est indiqué maintenant, puis envoyez à nouveau votre correction.", designFinding: DESIGN_FINDING_WORDS.fr },
    it: { stateCountMissing: "Impossibile leggere il numero di cose in «{{state}}».", showDecided: "Mostra decisi", cancel: "Annulla", cannotRelate: "Questa pagina non può collegare una riga tramite «{{predicate}}».", rosterUnreadable: "Impossibile leggere l’elenco da cui scegliere.", cannotPress: "Questa pagina non può inviare modifiche.", choiceNamesNothing: "Questa pagina non contiene alcuna cosa «{{thing}}», che questa scelta nomina.", chooseEachLine: "Il progetto e la proposta inviata differiscono qui. Scegliere uno dei due per ogni riga, poi inviare di nuovo.", sideProject: "Progetto", sideSubmission: "Proposta inviata", noValue: "nessun valore", keptInTheProject: "I valori propri del progetto sono stati mantenuti:", cannotReadChanges: "Questa pagina non può leggere che cosa è cambiato.", changesUnreadable: "Impossibile leggere che cosa è cambiato.", changedSincePromotion: "Modifiche dopo la promozione del {{at}}:", changedSinceDecision: "Modifiche dopo la decisione del {{at}}:", sameAsPromotion: "Nessun dato differisce dalla promozione del {{at}}.", sameAsDecision: "Nessun dato differisce dalla decisione del {{at}}.", changedFromTo: "{{subject}}: {{earlier}} → {{now}}", earlierNotKnown: "valore precedente non noto", nothingToChange: "Non è stato inserito nulla di nuovo, quindi nulla è stato modificato.", changedMeanwhile: "Nel frattempo qualcun altro ha modificato questi dati, quindi non è stato salvato nulla. Verificare che cosa è indicato ora, poi inviare di nuovo la correzione.", designFinding: DESIGN_FINDING_WORDS.it },
    nl: { stateCountMissing: "Het aantal dingen in ‘{{state}}’ kon niet worden gelezen.", showDecided: "Besliste tonen", cancel: "Annuleren", cannotRelate: "Deze pagina kan een rij niet verbinden via ‘{{predicate}}’.", rosterUnreadable: "De lijst om uit te kiezen kon niet worden gelezen.", cannotPress: "Deze pagina kan geen wijzigingen verzenden.", choiceNamesNothing: "Deze pagina bevat geen ding ‘{{thing}}’, dat deze keuze noemt.", chooseEachLine: "Het project en de inzending verschillen hier. Kies er één voor elke regel en verzend opnieuw.", sideProject: "Project", sideSubmission: "Inzending", noValue: "geen waarde", keptInTheProject: "De eigen waarden van het project zijn behouden:", cannotReadChanges: "Deze pagina kan niet lezen wat er is gewijzigd.", changesUnreadable: "Wat er is gewijzigd, kon niet worden gelezen.", changedSincePromotion: "Gewijzigd sinds de bevordering van {{at}}:", changedSinceDecision: "Gewijzigd sinds de beslissing van {{at}}:", sameAsPromotion: "Geen enkel gegeven verschilt van de bevordering van {{at}}.", sameAsDecision: "Geen enkel gegeven verschilt van de beslissing van {{at}}.", changedFromTo: "{{subject}}: {{earlier}} → {{now}}", earlierNotKnown: "eerdere waarde niet bekend", nothingToChange: "Er is niets nieuws ingevuld, dus is er niets gewijzigd.", changedMeanwhile: "Iemand anders heeft dit intussen gewijzigd, dus is er niets opgeslagen. Controleer wat er nu staat en verzend uw correctie opnieuw.", designFinding: DESIGN_FINDING_WORDS.nl },
    ar: { stateCountMissing: "تعذّرت قراءة عدد الأشياء في «{{state}}».", showDecided: "إظهار ما تقرّر", cancel: "إلغاء", cannotRelate: "لا تستطيع هذه الصفحة ربط صف عبر «{{predicate}}».", rosterUnreadable: "تعذّرت قراءة القائمة للاختيار منها.", cannotPress: "لا تستطيع هذه الصفحة إرسال تغييرات.", choiceNamesNothing: "لا تحتوي هذه الصفحة على الشيء «{{thing}}» الذي يسمّيه هذا الخيار.", chooseEachLine: "يختلف المشروع والطلب المقدَّم هنا. اختر أحدهما لكل سطر، ثم أرسل من جديد.", sideProject: "المشروع", sideSubmission: "الطلب المقدَّم", noValue: "لا قيمة", keptInTheProject: "أُبقيت قيم المشروع كما هي:", cannotReadChanges: "لا تستطيع هذه الصفحة قراءة ما تغيّر.", changesUnreadable: "تعذّرت قراءة ما تغيّر.", changedSincePromotion: "ما تغيّر منذ الترقية بتاريخ {{at}}:", changedSinceDecision: "ما تغيّر منذ القرار بتاريخ {{at}}:", sameAsPromotion: "لا يختلف أي مُدخل عن الترقية بتاريخ {{at}}.", sameAsDecision: "لا يختلف أي مُدخل عن القرار بتاريخ {{at}}.", changedFromTo: "{{subject}}: {{earlier}} ← {{now}}", earlierNotKnown: "القيمة السابقة غير معروفة", nothingToChange: "لم يُدخَل أي شيء جديد، لذلك لم يتغيّر شيء.", changedMeanwhile: "غيّر شخص آخر هذا في هذه الأثناء، لذلك لم يُحفَظ شيء. تحقّق مما هو مذكور الآن، ثم أرسل تصحيحك من جديد.", designFinding: DESIGN_FINDING_WORDS.ar }
  };
  var TENDRIL_SENTENCE_OPTIONS = { fallbackLng: BASE_LANGUAGE, interpolation: { escapeValue: false } };
  function tendrilWord(key, values) {
    return instance.t(key, { ...values, ns: TENDRIL_NAMESPACE, ...TENDRIL_SENTENCE_OPTIONS });
  }

  // vos.Tendril/src/i18n/termWording.ts
  function wordsInLanguage(words, language) {
    return words?.[language] ?? words?.[primarySubtag(language)] ?? words?.[BASE_LANGUAGE];
  }
  function shownText(stated, language) {
    return wordsInLanguage(wordingIn(stated) ?? void 0, language) ?? String(stated);
  }
  function wordingIn(stated) {
    if (typeof stated !== "string") return null;
    try {
      const parsed = JSON.parse(stated);
      if (parsed === null || typeof parsed !== "object" || Array.isArray(parsed)) return null;
      const words = Object.entries(parsed).filter((entry) => typeof entry[1] === "string");
      return words.length > 0 ? Object.fromEntries(words) : null;
    } catch {
      return null;
    }
  }

  // vos.Tendril/src/wording/formatNumber.ts
  var formats = /* @__PURE__ */ new Map();
  function numberIn(value, language, options = {}) {
    const key = `${language}|${JSON.stringify(options)}`;
    let format = formats.get(key);
    if (!format) {
      format = new Intl.NumberFormat(language, { numberingSystem: "latn", ...options });
      formats.set(key, format);
    }
    return format.format(value);
  }
  var dateFormats = /* @__PURE__ */ new Map();
  function dateIn(at, language, options) {
    const key = `${language}|${JSON.stringify(options)}`;
    let format = dateFormats.get(key);
    if (!format) {
      format = new Intl.DateTimeFormat(language, { numberingSystem: "latn", ...options });
      dateFormats.set(key, format);
    }
    return format.format(at);
  }
  var FIRST_STRONG_ISOLATE = "⁨";
  var POP_DIRECTIONAL_ISOLATE = "⁩";
  function unitIn(unit, language) {
    return isRightToLeft(language) ? `${FIRST_STRONG_ISOLATE}${unit}${POP_DIRECTIONAL_ISOLATE}` : unit;
  }
  function formatWithUnitIn(value, format, unit, language) {
    const figure = formatNumberIn(value, format, language);
    return unit && figure !== NO_FIGURE ? `${figure} ${unitIn(unit, language)}` : figure;
  }
  var NO_FIGURE = "—";
  function formatNumberIn(value, format, language) {
    if (value === null || value === void 0 || isNaN(value)) return NO_FIGURE;
    switch (format) {
      case "integer":
        return numberIn(Math.round(value), language);
      case "decimal1":
        return numberIn(value, language, { minimumFractionDigits: 1, maximumFractionDigits: 1 });
      case "decimal2":
        return numberIn(value, language, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
      case "percent":
        return numberIn(value, language, { style: "percent", maximumFractionDigits: 0 });
      case "percent1":
        return numberIn(value, language, { style: "percent", minimumFractionDigits: 1, maximumFractionDigits: 1 });
      case "percentOutOf100":
        return numberIn(value / 100, language, { style: "percent", maximumFractionDigits: 0 });
      case "hours":
        return `${numberIn(value, language, { minimumFractionDigits: 1, maximumFractionDigits: 1 })} h`;
      case "money":
        return numberIn(value, language, { style: "currency", currency: "USD" });
      case "compact":
        return numberIn(value, language, { notation: "compact", maximumFractionDigits: 1 });
      case "bytes":
        return formatBytes(value, language);
      case "latitude":
        return formatDegrees(value, "N", "S", language);
      case "longitude":
        return formatDegrees(value, "E", "W", language);
      case "utcOffset":
        return formatUtcOffset(value);
      default:
        return numberIn(value, language);
    }
  }
  function formatDegrees(value, positive, negative, language) {
    const degrees = numberIn(Math.abs(value), language, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    return `${degrees}° ${value < 0 ? negative : positive}`;
  }
  function formatUtcOffset(seconds) {
    const wholeMinutes = Math.round(Math.abs(seconds) / 60);
    const hours = Math.floor(wholeMinutes / 60);
    const minutes = wholeMinutes % 60;
    const sign = seconds < 0 && wholeMinutes > 0 ? "-" : "+";
    return minutes === 0 ? `UTC${sign}${hours}` : `UTC${sign}${hours}:${String(minutes).padStart(2, "0")}`;
  }
  var BYTE_UNITS = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
  var BYTE_FRACTION_DIGITS = 1;
  function roundedAsShown(figure) {
    return Math.round(figure * 10 ** BYTE_FRACTION_DIGITS) / 10 ** BYTE_FRACTION_DIGITS;
  }
  function formatBytes(value, language) {
    const size = Math.abs(value);
    let unitIndex = 0;
    while (unitIndex < BYTE_UNITS.length - 1 && roundedAsShown(size / 1024 ** unitIndex) >= 1024) {
      unitIndex++;
    }
    const figure = numberIn(value / 1024 ** unitIndex, language, { maximumFractionDigits: BYTE_FRACTION_DIGITS });
    return `${figure} ${BYTE_UNITS[unitIndex]}`;
  }

  // vos.Tendril/src/wording/verdictSentence.ts
  var PLACEHOLDER = /\{(\w+)(?::(\w+))?\}/g;
  var isTheJudgedFigure = (name) => name === "value" || name === "target";
  function propertiesNamedIn(reads) {
    return [...new Set([...reads.matchAll(PLACEHOLDER)].map(([, name]) => name))].filter((name) => !isTheJudgedFigure(name));
  }
  function verdictSentence(reads, figures, language, format, unit) {
    const named = figures.named ?? {};
    const substituted = reads.replace(PLACEHOLDER, (written, name, ownFormat) => {
      const figureFormat = ownFormat ?? format;
      if (!isTheJudgedFigure(name)) return Object.hasOwn(named, name) ? namedFigureIn(named[name], figureFormat, language) : written;
      const figure = name === "value" ? figures.value : figures.target;
      return figure === null ? "" : formatWithUnitIn(figure, figureFormat, unit, language);
    });
    return substituted.replace(/\s{2,}/g, " ").trim();
  }
  function namedFigureIn(held2, format, language) {
    if (typeof held2 === "string") return shownText(held2, language);
    return formatNumberIn(held2, format, language);
  }

  // vos.Tendril/src/api/compareNames.ts
  var collators = /* @__PURE__ */ new Map();
  function compareNamesIn(language) {
    let collator = collators.get(language);
    if (!collator) {
      collator = new Intl.Collator(language);
      collators.set(language, collator);
    }
    return collator.compare;
  }

  // vos.Tendril/src/api/platformRoles.ts
  var BINDS_PREDICATE_NAME = "binds";
  var PAGE_ROLE_ID = "a18768bc-b4e7-513c-864f-842d674c1858";
  var DISPLAY_SETTINGS_ROLE_ID = "1cb6206a-2726-5008-8188-698b299f5665";
  var PREDICATE_ROLE_ID = "86743302-6588-5a93-b6a5-0dde78b092c1";

  // vos.Tendril/src/api/propertyNames.ts
  var PROPERTY_NAME_ROLE = "a44ad23e-44ed-5992-8360-1fdabc1a6240";
  var NAMED_PROPERTY = "namedProperty";
  var PROPERTY_NAME_WORDING = "wording";
  var NAMES_PROPERTY_OF_PREDICATE = "namesPropertyOf";

  // vos.Tendril/src/api/dashboardApi.ts
  function declaredPredicates(relationships, predicateNameToId, isChildren, byId) {
    const bindsId = predicateNameToId.get(BINDS_PREDICATE_NAME);
    const root = relationships.find((r) => r.SubjectId === PREDICATE_ROLE_ID && r.PredicateId === bindsId)?.TargetId;
    if (!bindsId || !root) return [];
    const found = [];
    const seen = /* @__PURE__ */ new Set([root]);
    const waiting = [...isChildren.get(root) ?? []];
    while (waiting.length > 0) {
      const id = waiting.pop();
      if (seen.has(id)) continue;
      seen.add(id);
      const held2 = byId.get(id);
      if (held2) found.push(held2);
      waiting.push(...isChildren.get(id) ?? []);
    }
    return found;
  }
  function buildModelIndex(things, relationships) {
    const byId = /* @__PURE__ */ new Map();
    const byName = /* @__PURE__ */ new Map();
    const kindsByName = /* @__PURE__ */ new Map();
    const otherTypesByName = /* @__PURE__ */ new Map();
    const archetypeIds = /* @__PURE__ */ new Set();
    for (const t2 of things) {
      byId.set(t2.Id, t2);
      if (!byName.has(t2.Name)) byName.set(t2.Name, t2);
      else if (t2.IsArchetype) {
        const others = otherTypesByName.get(t2.Name);
        if (others) others.push(t2.Id);
        else otherTypesByName.set(t2.Name, [t2.Id]);
      }
      if (t2.IsArchetype) {
        archetypeIds.add(t2.Id);
        if (!kindsByName.has(t2.Name)) kindsByName.set(t2.Name, t2);
      }
    }
    const predicateNameToId = /* @__PURE__ */ new Map();
    const predicateIdToName = /* @__PURE__ */ new Map();
    const relationshipsByPredicate = /* @__PURE__ */ new Map();
    for (const r of relationships) {
      const asserted = relationshipsByPredicate.get(r.PredicateId);
      if (asserted) asserted.push(r);
      else relationshipsByPredicate.set(r.PredicateId, [r]);
      const p = byId.get(r.PredicateId);
      if (p) {
        predicateIdToName.set(r.PredicateId, p.Name);
        if (!predicateNameToId.has(p.Name)) predicateNameToId.set(p.Name, r.PredicateId);
      }
    }
    const isId = predicateNameToId.get(IS_PREDICATE);
    const isChildren = /* @__PURE__ */ new Map();
    const isParents = /* @__PURE__ */ new Map();
    if (isId) {
      for (const r of relationships) {
        if (r.PredicateId !== isId) continue;
        const kids = isChildren.get(r.TargetId);
        if (kids) kids.push(r.SubjectId);
        else isChildren.set(r.TargetId, [r.SubjectId]);
        const parents = isParents.get(r.SubjectId);
        if (parents) parents.push(r.TargetId);
        else isParents.set(r.SubjectId, [r.TargetId]);
      }
    }
    for (const predicate of declaredPredicates(relationships, predicateNameToId, isChildren, byId)) {
      predicateIdToName.set(predicate.Id, predicate.Name);
      if (!predicateNameToId.has(predicate.Name)) predicateNameToId.set(predicate.Name, predicate.Id);
    }
    return {
      byId,
      byName,
      kindsByName,
      otherTypesByName,
      relationships,
      relationshipsByPredicate,
      predicateNameToId,
      predicateIdToName,
      isChildren,
      archetypeIds,
      isParents,
      archetypeMembers: /* @__PURE__ */ new Map(),
      adjacencyByPredicate: /* @__PURE__ */ new Map(),
      dashboards: /* @__PURE__ */ new Map(),
      propertyNames: null
    };
  }
  function adjacency(predicateId, inbound, index) {
    const key = `${predicateId}:${inbound ? "in" : "out"}`;
    const built = index.adjacencyByPredicate.get(key);
    if (built) return built;
    const edges = /* @__PURE__ */ new Map();
    for (const r of index.relationshipsByPredicate.get(predicateId) ?? []) {
      const [from, to] = inbound ? [r.TargetId, r.SubjectId] : [r.SubjectId, r.TargetId];
      const next = edges.get(from);
      if (next) next.push(to);
      else edges.set(from, [to]);
    }
    index.adjacencyByPredicate.set(key, edges);
    return edges;
  }
  function thingIdsOfArchetype(kindId, index) {
    const answered = index.archetypeMembers.get(kindId);
    if (answered) return answered;
    const out = instancesBelow(index.byId.has(kindId) ? [kindId] : [], index);
    index.archetypeMembers.set(kindId, out);
    return out;
  }
  function predicateIdOf(reference, index) {
    return index.predicateIdToName.has(reference) ? reference : void 0;
  }
  function relationshipTypeOf(reference, index) {
    const name = index.predicateIdToName.get(reference);
    return name === void 0 ? void 0 : { id: reference, name };
  }
  function typeIdsNamed(name, index) {
    const first = index.byName.get(name);
    return first ? [first.Id, ...index.otherTypesByName.get(name) ?? []] : [];
  }
  function thingsRelatedTo(subjectId, predicateReference, index) {
    const predicateId = predicateIdOf(predicateReference, index);
    if (!predicateId) return [];
    return (adjacency(predicateId, false, index).get(subjectId) ?? []).flatMap((id) => index.byId.get(id) ?? []);
  }
  function boundBy(roleId, index) {
    const bindsId = index.predicateNameToId.get(BINDS_PREDICATE_NAME);
    if (!bindsId) return [];
    return adjacency(bindsId, false, index).get(roleId) ?? [];
  }
  function instancesBelow(typeIds, index) {
    const out = /* @__PURE__ */ new Set();
    const seen = /* @__PURE__ */ new Set();
    const frontier = [...typeIds];
    while (frontier.length) {
      const current = frontier.pop();
      if (seen.has(current)) continue;
      seen.add(current);
      for (const childId of index.isChildren.get(current) ?? []) {
        if (index.archetypeIds.has(childId)) frontier.push(childId);
        else out.add(childId);
      }
    }
    return out;
  }
  function thingsOfArchetype(kindId, index) {
    return thingsWithIds(thingIdsOfArchetype(kindId, index), index);
  }
  function thingsOfArchetypeBoundBy(roleId, index) {
    const archetype = thingIdBoundBy(roleId, index);
    return archetype ? thingsWithIds(instancesBelow([archetype], index), index) : [];
  }
  function thingIdBoundBy(roleId, index) {
    const bound2 = boundBy(roleId, index);
    return bound2.length === 1 ? bound2[0] : void 0;
  }
  function thingsWithIds(ids, index) {
    const out = [];
    for (const id of ids) {
      const t2 = index.byId.get(id);
      if (t2) out.push(t2);
    }
    return out;
  }
  function discoverDashboardsFromIndex(index, language = BASE_LANGUAGE) {
    const listed = index.dashboards.get(language);
    if (listed) return listed;
    const parsed = index.dashboards.values().next().value;
    if (parsed) {
      const inThisLanguage = [...parsed].sort((a, b) => compareNamesIn(language)(a.name, b.name));
      index.dashboards.set(language, inThisLanguage);
      return inThisLanguage;
    }
    const found = thingsOfArchetypeBoundBy(PAGE_ROLE_ID, index).map((thing) => ({
      thing,
      specification: parseSpecification(effectiveProperties(thing, index)[DASHBOARD_SPECIFICATION_PROPERTY])
    }));
    found.sort((a, b) => compareNamesIn(language)(a.thing.Name, b.thing.Name));
    const slugs = found.map((d) => slugOf(d.thing.Name));
    const bearers = /* @__PURE__ */ new Map();
    for (const slug of slugs) bearers.set(slug, (bearers.get(slug) ?? 0) + 1);
    const out = found.map((d, i) => ({
      id: d.thing.Id,
      name: d.thing.Name,
      routeKey: slugs[i] && bearers.get(slugs[i]) === 1 ? slugs[i] : d.thing.Id,
      specification: d.specification
    }));
    index.dashboards.set(language, out);
    return out;
  }
  function slugOf(name) {
    return name.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "");
  }
  function parseSpecification(raw) {
    let object = raw;
    if (typeof raw === "string") {
      try {
        object = JSON.parse(raw);
      } catch {
        return null;
      }
    }
    if (object && typeof object === "object" && Array.isArray(object.sections)) {
      return object;
    }
    return null;
  }
  function scopeEntities(specification, index, language = BASE_LANGUAGE) {
    if (!specification.compare) return [];
    return thingsOfArchetype(specification.compare.archetype, index).map((t2) => ({ id: t2.Id, name: t2.Name })).sort((a, b) => compareNamesIn(language)(a.name, b.name));
  }
  function namesInOrder(context) {
    return compareNamesIn(context.language ?? BASE_LANGUAGE);
  }
  function containerFor(scope, context) {
    if (!scope || !context.scopeId || scope.direction === "in") return null;
    return { within: context.scopeId };
  }
  async function stateMemberIds(state, context) {
    return new Set((await context.reads.thingsInState(state)).Things?.map((t2) => t2.Id) ?? []);
  }
  function nullableNumber(value) {
    const asNumber2 = number(value);
    return isNaN(asNumber2) ? null : asNumber2;
  }
  function scopeMemberIds(scope, context) {
    if (!scope || !context.scopeId) return null;
    const predicateId = predicateIdOf(scope.viaPredicate, context.index);
    if (!predicateId) return /* @__PURE__ */ new Set();
    const edges = adjacency(predicateId, scope.direction === "in", context.index);
    const members = /* @__PURE__ */ new Set();
    const walked = /* @__PURE__ */ new Set([context.scopeId]);
    const frontier = [context.scopeId];
    while (frontier.length) {
      for (const next of edges.get(frontier.pop()) ?? []) {
        if (walked.has(next)) continue;
        walked.add(next);
        members.add(next);
        frontier.push(next);
      }
    }
    return members;
  }
  function number(v) {
    if (typeof v === "number") return v;
    if (typeof v === "boolean") return v ? 1 : 0;
    return NaN;
  }
  function passesFilters(thing, filters, index) {
    if (!filters) return true;
    for (const f of filters) {
      const v = propertyValue(thing, f.property, index);
      switch (f.operator) {
        case "=":
          if (v !== f.value) return false;
          break;
        case "!=":
          if (v === f.value) return false;
          break;
        case ">":
          if (!(number(v) > number(f.value))) return false;
          break;
        case ">=":
          if (!(number(v) >= number(f.value))) return false;
          break;
        case "<":
          if (!(number(v) < number(f.value))) return false;
          break;
        case "<=":
          if (!(number(v) <= number(f.value))) return false;
          break;
        case "in":
          if (!Array.isArray(f.value) || !f.value.includes(v)) return false;
          break;
      }
    }
    return true;
  }
  function referencedThing(reference, context) {
    if (!reference || reference === SCOPE_REFERENCE) return context.scopeId ? context.index.byId.get(context.scopeId) ?? null : null;
    return context.index.byId.get(reference) ?? null;
  }
  function followRelationship(fromIds, step, index) {
    const predicateId = predicateIdOf(step.predicate, index);
    if (!predicateId) return [];
    const edges = adjacency(predicateId, step.direction === "in", index);
    const reached = /* @__PURE__ */ new Set();
    for (const id of fromIds) {
      for (const target of edges.get(id) ?? []) reached.add(target);
    }
    if (!step.archetype) return [...reached];
    const ofArchetype = thingIdsOfArchetype(step.archetype, index);
    return [...reached].filter((id) => ofArchetype.has(id));
  }
  async function followStep(fromIds, step, context) {
    let ids = followRelationship(fromIds, step, context.index);
    if (step.inState && ids.length) {
      const inState = await stateMemberIds(step.inState, context);
      ids = ids.filter((id) => inState.has(id));
    }
    if (step.notInState && ids.length) {
      const excluded = await stateMemberIds(step.notInState, context);
      ids = ids.filter((id) => !excluded.has(id));
    }
    return ids;
  }
  function propertyNamesByArchetype(index) {
    if (index.propertyNames) return index.propertyNames;
    const names = /* @__PURE__ */ new Map();
    index.propertyNames = names;
    const predicateId = index.predicateNameToId.get(NAMES_PROPERTY_OF_PREDICATE);
    if (!predicateId) return names;
    const namedArchetypes = adjacency(predicateId, false, index);
    for (const nameId of instancesBelow(boundBy(PROPERTY_NAME_ROLE, index), index)) {
      const name = index.byId.get(nameId);
      if (!name) continue;
      const properties = effectiveProperties(name, index);
      const property = properties[NAMED_PROPERTY];
      if (typeof property !== "string" || !wordingIn(properties[PROPERTY_NAME_WORDING])) continue;
      for (const archetypeId of namedArchetypes.get(nameId) ?? []) {
        const byProperty = names.get(archetypeId) ?? /* @__PURE__ */ new Map();
        names.set(archetypeId, byProperty);
        byProperty.set(property, name);
      }
    }
    return names;
  }
  function declaredWords(property, holderIds, index) {
    const name = nearestPropertyName(property, holderIds, index);
    return name ? wordingIn(effectiveProperties(name, index)[PROPERTY_NAME_WORDING]) ?? void 0 : void 0;
  }
  function propertyNameOf(thing, property, index) {
    return nearestPropertyName(property, [thing.Id], index);
  }
  function nearestPropertyName(property, holderIds, index) {
    const names = propertyNamesByArchetype(index);
    const seen = /* @__PURE__ */ new Set();
    let level = holderIds;
    while (level.length) {
      for (const id of level) {
        const name = names.get(id)?.get(property);
        if (name) return name;
      }
      const above = [];
      for (const id of level) {
        seen.add(id);
        for (const parentId of index.isParents.get(id) ?? []) if (!seen.has(parentId)) above.push(parentId);
      }
      level = above;
    }
    return void 0;
  }
  function leafInfluences(property, definitions, sign, visiting) {
    const definition = definitions[property];
    if (!definition) return [];
    visiting.add(property);
    const rises = new Set(definition.RisesWith ?? []);
    const falls = new Set(definition.FallsWith ?? []);
    const memberKind = definition.Expression === void 0 ? definition.RelatedType ?? void 0 : void 0;
    const leaves = [];
    for (const term of definition.Reads ?? []) {
      const direction = rises.has(term) ? 1 : falls.has(term) ? -1 : 0;
      const composed = sign * direction;
      if (composed === 0 || definition.Expression === void 0) {
        leaves.push({ term, memberKind, sign: composed });
      } else {
        const below = definitions[term] && !visiting.has(term) ? leafInfluences(term, definitions, composed, visiting) : [];
        leaves.push(...below.length ? below : [{ term, sign: composed }]);
      }
    }
    visiting.delete(property);
    return leaves;
  }
  function inputsOf(thing, index, figure) {
    const definitions = effectiveDerivedDefinitions(thing, index);
    const inputs = [];
    const leftOut = [];
    for (const derived of figure === void 0 ? Object.keys(definitions) : [figure]) {
      const routes = /* @__PURE__ */ new Map();
      for (const leaf of leafInfluences(derived, definitions, 1, /* @__PURE__ */ new Set())) {
        const key = `${leaf.term}\0${leaf.memberKind ?? ""}`;
        const seen = routes.get(key);
        if (!seen) routes.set(key, { ...leaf, ...leaf.sign === 0 ? { reason: "noDirection" } : {} });
        else if (seen.sign !== leaf.sign && !seen.reason) Object.assign(seen, { sign: 0, reason: "routesDisagree" });
      }
      for (const leaf of routes.values()) {
        const held2 = leaf.memberKind !== void 0 ? { memberKind: leaf.memberKind } : {};
        if (leaf.reason) {
          leftOut.push({ figure: derived, term: leaf.term, ...held2, reason: leaf.reason });
          continue;
        }
        const holderIds = leaf.memberKind !== void 0 ? typeIdsNamed(leaf.memberKind, index) : [thing.Id];
        const words = declaredWords(leaf.term, holderIds, index);
        inputs.push({
          figure: derived,
          term: leaf.term,
          ...leaf.memberKind !== void 0 ? held2 : { heldBy: thing.Id },
          figureMoves: leaf.sign > 0 ? "with" : "against",
          ...words ? { words } : {}
        });
      }
    }
    return { inputs, leftOut };
  }
  function absentInputsOf(thing, index, figure) {
    const definitions = effectiveDerivedDefinitions(thing, index);
    const values = effectiveProperties(thing, index);
    const absent = /* @__PURE__ */ new Map();
    const visiting = /* @__PURE__ */ new Set();
    const missesBelow = (property) => {
      const definition = definitions[property];
      let found = false;
      const miss = (input) => {
        found = true;
        const key = JSON.stringify(input);
        if (!absent.has(key)) absent.set(key, input);
      };
      visiting.add(property);
      if (definition.Expression === void 0) {
        for (const term of definition.Reads ?? []) miss(definition.RelatedType !== void 0 ? { term, heldByEachMemberOfKind: definition.RelatedType } : { term });
      } else {
        for (const term of definition.Reads ?? []) {
          if (values[term] != null) continue;
          const followed = definitions[term] !== void 0 && !visiting.has(term) && missesBelow(term);
          if (!followed) miss({ term });
        }
        for (const { Path, Term } of definition.ReadsAlong ?? []) {
          if (!thingsAlongPath(thing, Path, index).some((holder) => effectiveProperties(holder, index)[Term] != null))
            miss({ term: Term, along: Path });
        }
      }
      visiting.delete(property);
      return found;
    };
    if (values[figure] == null && definitions[figure] !== void 0) missesBelow(figure);
    return [...absent.values()];
  }
  function thingsAlongPath(thing, path, index) {
    let reached = [thing.Id];
    for (const step of path) {
      const predicateId = index.predicateNameToId.get(step.Predicate);
      if (!predicateId) return [];
      const edges = adjacency(predicateId, step.Direction === "Incoming", index);
      const ofKind = step.Kind === void 0 ? void 0 : instancesBelow(typeIdsNamed(step.Kind, index), index);
      reached = [...new Set(reached.flatMap((id) => edges.get(id) ?? []))].filter((id) => ofKind === void 0 || ofKind.has(id));
    }
    return thingsWithIds(reached, index);
  }
  function leversFor(property, operator, judged, index) {
    const figureMustRise = operator === "<" || operator === "<=" ? true : operator === ">" || operator === ">=" ? false : null;
    if (figureMustRise === null) return [];
    return inputsOf(judged, index, property).inputs.map((input) => ({
      term: input.term,
      ...input.memberKind !== void 0 ? { memberArchetype: input.memberKind } : {},
      direction: input.figureMoves === "with" === figureMustRise ? "raise" : "lower",
      ...input.words ? { words: input.words } : {}
    }));
  }
  async function thingsReached(reference, via, context) {
    const start = referencedThing(reference, context);
    if (!start) return [];
    if (!via?.length) return [start];
    let reached = [start.Id];
    for (const step of via) {
      reached = await followStep(reached, step, context);
      if (!reached.length) return [];
    }
    return reached.map((id) => context.index.byId.get(id)).filter((t2) => !!t2).sort((a, b) => namesInOrder(context)(a.Name, b.Name));
  }
  async function recordedSourceOf(carrying, source, context) {
    if (!source) return { source: null, resolvedAt: null };
    const reached = await thingsReached(carrying.Id, source.via, context);
    if (!reached.length) return { source: null, resolvedAt: null };
    const named = reached.map((t2) => t2.Name).join(", ");
    if (reached.length > 1 || !source.resolvedAt) return { source: named, resolvedAt: null };
    const resolved = propertyValue(reached[0], source.resolvedAt, context.index);
    return { source: named, resolvedAt: resolved == null ? null : String(resolved) };
  }
  async function withComputedColumns(rows, computed, context) {
    if (!computed?.length) return rows;
    return Promise.all(
      rows.map(async (row) => {
        const rowContext = { ...context, scopeId: row.id ?? null };
        const values = await Promise.all(computed.map((column) => resolveBinding(column.value, rowContext)));
        computed.forEach((column, i) => row[column.key] = column.value.kind === "thingList" ? asRows(values[i]) : asCell(values[i]));
        return row;
      })
    );
  }
  function withScope(body, scopeId) {
    if (body === SCOPE_REFERENCE) return scopeId;
    if (Array.isArray(body)) return body.map((item) => withScope(item, scopeId));
    if (body && typeof body === "object") {
      return Object.fromEntries(
        Object.entries(body).map(([key, value]) => [key, withScope(value, scopeId)])
      );
    }
    return body;
  }
  function selectPath(object, path) {
    if (!path) return object;
    return path.split(".").reduce((acc, key) => {
      if (acc && typeof acc === "object") return acc[key];
      return void 0;
    }, object);
  }
  function aggregateMembers(binding, context) {
    const members = scopeMemberIds(binding.scope, context);
    const ofArchetype = thingIdsOfArchetype(binding.archetype, context.index);
    const candidates = members ? [...members].filter((id) => ofArchetype.has(id)) : [...ofArchetype];
    return candidates.map((id) => context.index.byId.get(id)).filter((t2) => !!t2 && passesFilters(t2, binding.where, context.index));
  }
  function aggregateValue(binding, members, context) {
    if (binding.reduction === "count") return members.length;
    const values = members.map((t2) => number(propertyValue(t2, binding.property ?? "", context.index))).filter((n) => !isNaN(n));
    if (!values.length) return 0;
    switch (binding.reduction) {
      case "sum":
        return values.reduce((a, b) => a + b, 0);
      case "average":
        return values.reduce((a, b) => a + b, 0) / values.length;
      case "min":
        return Math.min(...values);
      case "max":
        return Math.max(...values);
    }
    return 0;
  }
  function divide(top, bottom) {
    if (top === null || bottom === null || bottom === 0) return null;
    return top / bottom;
  }
  async function resolveBinding(binding, context) {
    switch (binding.kind) {
      case "const":
        return binding.value;
      case "property":
        return resolveProperty(binding, context);
      case "aggregate":
        return aggregateValue(binding, aggregateMembers(binding, context), context);
      case "ratio": {
        const [numerator, denominator] = await Promise.all([
          resolveBinding(binding.numerator, context),
          resolveBinding(binding.denominator, context)
        ]);
        return divide(asNumber(numerator), asNumber(denominator));
      }
      case "related":
        return resolveRelated(binding, context);
      case "value":
        return resolveValue(binding, context);
      case "stateOf":
        return resolveStateOf(binding, context);
      case "verdict":
        return resolveVerdict(binding, context);
      case "origin":
        return resolveOrigin(binding, context);
      case "working":
        return resolveWorking(binding, context);
      case "compareEntities":
        return resolveCompareEntities(binding, context);
      case "stateCount":
        return resolveStateCount(binding, context);
      case "stateList":
        return resolveStateList(binding, context);
      case "thingList":
        return resolveThingList(binding, context);
      case "timeseries":
        return resolveTimeseries(binding, context);
      case "latest": {
        const points = await seriesPoints(binding.series, context);
        return points?.length ? points[points.length - 1] : null;
      }
      case "service":
        return resolveService(binding, context);
      case "history":
        return resolveHistory(binding, context).catch(() => null);
    }
  }
  function resolveProperty(binding, context) {
    if (binding.thing === SCOPE_REFERENCE) {
      if (context.scopeId) {
        const t3 = context.index.byId.get(context.scopeId);
        return t3 ? textOrNumber(propertyValue(t3, binding.property, context.index)) : null;
      }
      const entities = context.compareArchetype ? thingsOfArchetype(context.compareArchetype, context.index) : [];
      const values = entities.map((t3) => number(propertyValue(t3, binding.property, context.index))).filter((n) => !isNaN(n));
      return values.length ? values.reduce((a, b) => a + b, 0) / values.length : null;
    }
    const t2 = referencedThing(binding.thing, context);
    return t2 ? textOrNumber(propertyValue(t2, binding.property, context.index)) : null;
  }
  function textOrNumber(value) {
    if (value === void 0 || value === null) return null;
    return typeof value === "string" ? value : number(value);
  }
  async function resolveRelated(binding, context) {
    const reached = await thingsReached(binding.thing, binding.via, context);
    if (!reached.length) return null;
    if (binding.identifier) return reached.map((thing) => thing.Id).sort().join(", ");
    const values = reached.map((t2) => binding.property ? propertyValue(t2, binding.property, context.index) : t2.Name).filter((v) => v != null && v !== "");
    if (!values.length) return null;
    if (values.length === 1 && typeof values[0] === "number") return values[0];
    const distinct = [...new Set(values.map(String))];
    if (distinct.length === 1) return distinct[0];
    const words = distinct.map((value) => wordsInLanguage(wordingIn(value) ?? void 0, context.language ?? BASE_LANGUAGE) ?? value);
    return words.sort(namesInOrder(context)).join(", ");
  }
  async function resolveValue(binding, context) {
    const reached = await thingsReached(binding.thing, binding.via, context);
    if (reached.length !== 1) return null;
    const held2 = reached[0];
    return heldAsIs(propertyValue(held2, binding.property, context.index), declaredTypeOf(held2, propertyReference(binding.property).name, context.index));
  }
  var GEOJSON_TYPE = "vos.GeoJson";
  var CHART_SHAPE_TYPE = "vos.ChartShape";
  var DERIVED_VALUE_TYPE = "vos.DerivedValue";
  function declaredTypeOf(held2, name, index) {
    const declared = effectivePropertyTypes(held2, index)[name];
    return declared === DERIVED_VALUE_TYPE ? effectiveDerivedDefinitions(held2, index)[name]?.PassedType : declared;
  }
  function heldAsIs(value, declaredType) {
    if (declaredType === GEOJSON_TYPE && typeof value === "string") return geometryIn(value);
    if (declaredType === CHART_SHAPE_TYPE && typeof value === "string") {
      const inChartUnits = geometryIn(value);
      return inChartUnits && { inChartUnits };
    }
    if (typeof value === "number" || typeof value === "string") return value;
    if (value === null || typeof value !== "object" || Array.isArray(value)) return null;
    return value;
  }
  function geometryIn(text) {
    try {
      const geometry = JSON.parse(text);
      return geometry !== null && typeof geometry === "object" && !Array.isArray(geometry) ? geometry : null;
    } catch {
      return null;
    }
  }
  async function resolveStateOf(binding, context) {
    const t2 = referencedThing(binding.thing, context);
    if (!t2) return null;
    for (const state of binding.states) {
      if ((await stateMemberIds(state, context)).has(t2.Id)) return state;
    }
    return null;
  }
  async function resolveVerdict(binding, context) {
    const judged = await thingsReached(binding.thing, binding.via, context);
    if (!judged.length) return [];
    const membership = await Promise.all(binding.states.map((c) => stateMemberIds(c.state, context)));
    const verdictsOf = await Promise.all(judged.map(async (thing) => {
      const held2 = binding.states.filter((_, i) => membership[i].has(thing.Id));
      if (!held2.length) return [];
      const ranges = await context.reads.thingRanges(thing.Id);
      const properties = effectiveProperties(thing, context.index);
      return held2.map((candidate) => {
        const range = ranges ? findRange(candidate.state, ranges) : void 0;
        const judgedAgainst = range?.Comparisons?.[0];
        const levers = candidate.levers && judgedAgainst ? leversFor(judgedAgainst.PropertyName, judgedAgainst.Operator, thing, context.index) : [];
        const reads = candidate.reads ?? wordsInLanguage(wordingIn(range?.Wording) ?? void 0, context.language ?? BASE_LANGUAGE);
        const named = propertiesNamedIn(reads ?? "");
        return {
          state: candidate.state,
          reads,
          property: judgedAgainst ? judgedAgainst.PropertyName : null,
          operator: judgedAgainst ? judgedAgainst.Operator : null,
          target: judgedAgainst ? nullableNumber(judgedAgainst.Value) : null,
          value: judgedAgainst ? nullableNumber(properties[judgedAgainst.PropertyName]) : null,
          ...levers.length ? { levers } : {},
          ...named.length ? { figures: figuresOf(thing, named, context.index), figuresOn: thing.Id } : {}
        };
      });
    }));
    return verdictsOf.flat();
  }
  function figuresOf(thing, names, index) {
    const properties = effectiveProperties(thing, index);
    const declared = [properties, effectivePropertyTypes(thing, index), effectiveDerivedDefinitions(thing, index)];
    return Object.fromEntries(names.filter((name) => declared.some((held2) => Object.hasOwn(held2, name))).map((name) => [name, textHeld(properties[name]) ?? nullableNumber(properties[name])]));
  }
  var textHeld = (value) => typeof value === "string" && value !== "" ? value : null;
  async function resolveOrigin(binding, context) {
    const carrying = await thingsReached(binding.thing, binding.via, context);
    return Promise.all(carrying.map(async (thing) => {
      const { origin, assumedFrom } = valueOrigin(thing, binding.property, context.index);
      const recorded = assumedFrom !== null ? { source: assumedFrom, resolvedAt: null } : await recordedSourceOf(thing, binding.source, context);
      return { origin, reads: binding.reads[origin] ?? null, ...recorded };
    }));
  }
  async function resolveWorking(binding, context) {
    const computing = await thingsReached(binding.thing, binding.via, context);
    return computing.flatMap((thing) => {
      const definition = effectiveDerivedDefinitions(thing, context.index)[binding.property];
      if (!definition) return [];
      const terms = definition.Reads ?? [];
      const formula = definition.Expression;
      if (formula === void 0) {
        return terms.map((term) => ({
          formula: null,
          term,
          memberArchetype: definition.RelatedType ?? null
        }));
      }
      const properties = effectiveProperties(thing, context.index);
      return terms.map((term) => ({
        formula,
        term,
        value: nullableNumber(properties[term])
      }));
    });
  }
  function resolveCompareEntities(binding, context) {
    const entities = context.compareArchetype ? thingsOfArchetype(context.compareArchetype, context.index) : [];
    entities.sort((a, b) => namesInOrder(context)(a.Name, b.Name));
    const rows = entities.map((t2) => {
      const row = { id: t2.Id, name: t2.Name };
      for (const p of binding.properties) row[p] = number(propertyValue(t2, p, context.index));
      return row;
    });
    return withComputedColumns(rows, binding.computed, context);
  }
  async function resolveStateCount(binding, context) {
    const container = containerFor(binding.scope, context);
    const narrowing = {
      type: binding.archetype,
      notIn: binding.excludeState ? [binding.excludeState] : void 0,
      ...container
    };
    const members = container ? null : scopeMemberIds(binding.scope, context);
    if (members) {
      const response2 = await context.reads.thingsInState(binding.state, narrowing);
      return (response2.Things ?? []).filter((t2) => members.has(t2.Id)).length;
    }
    const response = await context.reads.thingsInState(binding.state, { ...narrowing, countOnly: true });
    if (response.Count === void 0) throw new Error(tendrilWord("stateCountMissing", { state: binding.state }));
    return response.Count;
  }
  async function resolveStateList(binding, context, thingId) {
    const container = containerFor(binding.scope, context);
    const members = container ? null : scopeMemberIds(binding.scope, context);
    const response = await context.reads.thingsInState(binding.state, {
      type: binding.archetype,
      thing: thingId,
      // A Thing in a later stage still holds every earlier stage's state, so excluding the next stage's state keeps only the Things that reached this stage and no further.
      notIn: binding.excludeState ? [binding.excludeState] : void 0,
      // A cap the server applied would keep its first rows before the scope is narrowed here, so the cap is applied after narrowing.
      limit: members ? void 0 : binding.limit,
      properties: binding.properties,
      ...container
    });
    let list = response.Things ?? [];
    if (members) {
      list = list.filter((t2) => members.has(t2.Id));
      if (binding.limit) list = list.slice(0, binding.limit);
    }
    const rows = list.map((reference) => ({ id: reference.Id, name: reference.Name, ...reference.Properties ?? {} }));
    return withComputedColumns(rows, binding.computed, context);
  }
  async function resolveThingList(binding, context) {
    let list = thingsOfArchetype(binding.archetype, context.index);
    const members = scopeMemberIds(binding.scope, context);
    if (members) list = list.filter((t2) => members.has(t2.Id));
    if (binding.via?.length && context.scopeId) {
      const reached = new Set((await thingsReached(SCOPE_REFERENCE, binding.via, context)).map((t2) => t2.Id));
      list = list.filter((t2) => reached.has(t2.Id));
    }
    if (binding.where) list = list.filter((t2) => passesFilters(t2, binding.where, context.index));
    if (binding.inState && list.length) {
      const inState = new Set(((await context.reads.thingsInState(binding.inState, { type: binding.archetype })).Things ?? []).map((t2) => t2.Id));
      list = list.filter((t2) => inState.has(t2.Id));
    }
    list.sort((a, b) => namesInOrder(context)(a.Name, b.Name));
    if (binding.limit) list = list.slice(0, binding.limit);
    const rows = list.map((t2) => ({ id: t2.Id, name: t2.Name, ...propertiesByReference(t2, context.index) }));
    return withComputedColumns(rows, binding.computed, context);
  }
  async function resolveService(binding, context) {
    try {
      const response = await context.reads.fromService(binding.endpoint, withScope(binding.body ?? {}, context.scopeId));
      const picked = selectPath(response, binding.select);
      return picked ?? null;
    } catch {
      return null;
    }
  }
  var REDUCTIONS = {
    count: "Count",
    sum: "Sum",
    average: "Average",
    min: "Min",
    max: "Max"
  };
  var FOLDS = {
    count: (buckets) => buckets.reduce((total, bucket) => total + bucket, 0),
    sum: (buckets) => buckets.reduce((total, bucket) => total + bucket, 0),
    min: (buckets) => Math.min(...buckets),
    max: (buckets) => Math.max(...buckets)
  };
  async function seriesPoints(binding, context) {
    const kindName = context.index.byId.get(binding.archetype)?.Name ?? binding.archetype;
    if (binding.scope?.direction === "in") {
      context.warn?.(
        `timeseries over ${kindName}: the platform narrows to what a container reaches, so a scope reaching the other way cannot be asked for.`
      );
      return null;
    }
    const bucketsPerPoint = binding.bucketsPerPoint ?? 1;
    const fold = bucketsPerPoint === 1 ? (buckets) => buckets[0] : FOLDS[binding.reduction];
    if (!fold) {
      context.warn?.(
        `timeseries over ${kindName}: an ${binding.reduction} of several buckets is not the ${binding.reduction} of their values, so a point cannot be folded up from them.`
      );
      return null;
    }
    try {
      const answer = await context.reads.aggregate({
        function: REDUCTIONS[binding.reduction],
        memberType: binding.archetype,
        timestampProperty: binding.happenedAt,
        // A count reduces the members themselves, so naming a measure would ask for a value the
        // question is not about.
        measureProperty: binding.reduction === "count" ? void 0 : binding.property,
        // The oldest point covers buckets that start before it does, so the window runs back further
        // than the points do.
        windowSeconds: binding.bucketSeconds * (binding.buckets + bucketsPerPoint - 1),
        bucketSeconds: binding.bucketSeconds,
        ...containerFor(binding.scope, context)
      });
      const buckets = answer?.Buckets ?? [];
      const points = [];
      for (let oldest = 0; oldest + bucketsPerPoint <= buckets.length; oldest++)
        points.push(fold(buckets.slice(oldest, oldest + bucketsPerPoint)));
      return points;
    } catch {
      return null;
    }
  }
  async function resolveTimeseries(binding, context) {
    const points = await seriesPoints(binding, context);
    if (points === null) return null;
    if (binding.buckets > 1) return points;
    return points.length ? points[0] : null;
  }
  async function resolveHistory(binding, context) {
    if (!context.scopeId) return null;
    const entity = context.index.byId.get(context.scopeId);
    const offset = entity ? nullableNumber(effectiveProperties(entity, context.index)[UTC_OFFSET_PROPERTY]) : null;
    if (binding.calendarYears !== void 0 && offset === null) return null;
    const steps = await resolveSteps(binding.steps, context);
    if (!steps) return null;
    const answer = await context.reads.reduce({
      thingId: context.scopeId,
      property: binding.property,
      ...binding.windowSeconds !== void 0 ? { windowSeconds: binding.windowSeconds } : {},
      ...binding.calendarYears !== void 0 ? { calendarYears: binding.calendarYears } : {},
      ...binding.minimumDaysPerYear !== void 0 ? { minimumDaysPerYear: binding.minimumDaysPerYear } : {},
      ...offset !== null ? { utcOffsetSeconds: offset } : {},
      steps,
      ...binding.bins ? { bins: binding.bins } : {},
      ...binding.pairedWith ? { pairedWith: binding.pairedWith } : {}
    });
    if (binding.answer === "coverage")
      return [{ samples: answer.Samples, unpairedSamples: answer.UnpairedSamples ?? 0, unusableSamples: answer.UnusableSamples }];
    if (binding.answer === "countedYears") return answer.CountedYears ?? null;
    return answer.Groups.map((group) => ({ key: group.Key, value: group.Value }));
  }
  var STEP_PARAMETERS = ["percentile", "from", "to", "threshold"];
  async function resolveSteps(steps, context) {
    const resolved = [];
    for (const step of steps) {
      const numeric = { fold: step.fold, function: step.function };
      for (const name of STEP_PARAMETERS) {
        const given = step[name];
        if (given === void 0) continue;
        const value = typeof given === "number" ? given : asNumber(await resolveBinding(given, context));
        if (value === null) return null;
        numeric[name] = value;
      }
      if (step.minimumCount !== void 0) numeric.minimumCount = step.minimumCount;
      resolved.push(numeric);
    }
    return resolved;
  }
  function asNumber(r) {
    return typeof r === "number" && !isNaN(r) ? r : null;
  }
  function asCell(r) {
    if (typeof r === "string") return r;
    return asNumber(r);
  }
  function asRows(r) {
    return Array.isArray(r) && (r.length === 0 || typeof r[0] === "object") ? r : [];
  }
  function scaledRows(result, scale) {
    if (scale === void 0) return result;
    const rows = asRows(result);
    if (rows.length === 0) return result;
    return rows.map((row) => typeof row.value === "number" ? { ...row, value: row.value * scale } : row);
  }

  // vos.Tendril/src/api/askedOptions.ts
  var chooses = (field) => field.kind === "choice" || field.kind === "multichoice";
  function rostersForRow(fields, context, rowId) {
    const rowContext = { ...context, scopeId: rowId };
    return Promise.all(
      fields.map(async (field) => chooses(field) && field.options ? asRows(await resolveBinding(field.options, rowContext)) : [])
    );
  }

  // vos.Tendril/src/api/changesSincePromotion.ts
  var MOST_RECORDS_IN_ONE_REQUEST = 100;
  async function changesSincePromotion(recordIds, followedPredicateIds, reads) {
    const changes = /* @__PURE__ */ new Map();
    if (recordIds.length === 0) return changes;
    if (!reads.changesSincePromotion) throw new Error(tendrilWord("cannotReadChanges"));
    for (let start = 0; start < recordIds.length; start += MOST_RECORDS_IN_ONE_REQUEST) {
      const { records } = await reads.changesSincePromotion({
        RecordIds: recordIds.slice(start, start + MOST_RECORDS_IN_ONE_REQUEST),
        FollowedPredicateNames: followedPredicateIds
      });
      for (const record of records) changes.set(record.record, record);
    }
    return changes;
  }

  // vos.Tendril/src/api/dashboardWrites.ts
  async function postToEndpoint(reads, via, body, wordRefusal) {
    if (!reads.press) return { error: tendrilWord("cannotPress") };
    let answer;
    try {
      answer = await reads.press(routeOf(via), body) ?? {};
    } catch (refusal) {
      answer = { error: refusal instanceof Error ? refusal.message : String(refusal) };
    }
    reads.recordAction?.(`send a form to ${via}`, answer.error === void 0);
    if (answer.error === void 0) return answer;
    return { ...answer, error: wordRefusal?.(answer) ?? String(answer.error) };
  }
  function routeOf(via) {
    return isPlatformRoute(via) ? via : `/api/endpoints/${via}`;
  }
  function isPlatformRoute(via) {
    return via.startsWith("/");
  }

  // vos.Tendril/src/design/shownOnlyInTheConsole.ts
  var SHOWN_ONLY_IN_THE_CONSOLE = {
    action: "pageView.actionList",
    form: "pageView.form",
    overlayMap: "pageView.drawing",
    placesMap: "pageView.drawing"
  };
  var isShownOnlyInTheConsole = (type) => type in SHOWN_ONLY_IN_THE_CONSOLE;

  // vos.Tendril/src/api/studyInputs.ts
  var ADJUSTABLE_BY_ROLE = "7c909c7b-521e-5266-a5da-e391d8b84543";
  var SUBMITTER_ROLE = "5059dc1b-9e15-57e7-872b-66426c15f266";
  var HIGHEST_HELD_BY_ROLE = "08a322e3-69d2-58aa-878d-a5640708515e";
  var FALLS_BACK_TO_ROLE = "a5439b98-8724-5431-99ef-9c193026e40e";
  var SOURCE_STATUS_ROLE = "009cda2a-15f9-5d17-b541-88b56e25f64b";
  var UNSOURCED_ROLE = "242541f5-035a-5c0f-8620-18d2597d2053";
  var RESTS_ON_ROLE = "d3eedb90-75cf-56af-9c79-f83b700fc0fa";
  var MEASURED_IN_ROLE = "1e9303d9-d947-58ad-8ca1-ad7344f0b352";
  var NUMBER_WITHOUT_UNIT_ROLE = "48ce909e-7d61-5d0e-8dc3-dc79e4d5df0d";
  var YES_OR_NO_ROLE = "78f18b00-3e29-5b28-84d3-4db9462369dc";
  var FOLLOWED_FROM_AN_INPUT = [ADJUSTABLE_BY_ROLE, HIGHEST_HELD_BY_ROLE, FALLS_BACK_TO_ROLE, SOURCE_STATUS_ROLE, RESTS_ON_ROLE, MEASURED_IN_ROLE];
  var RECOGNISED_BESIDE_AN_INPUT = [SUBMITTER_ROLE, UNSOURCED_ROLE, NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE];
  var WORKED_OUT_TYPE = "vos.Derived";
  function inputOn(thing, property, index) {
    const name = propertyNameOf(thing, property, index);
    const declared = name ? effectiveProperties(name, index) : {};
    const value = effectiveProperties(thing, index)[property] ?? null;
    const type = effectivePropertyTypes(thing, index)[property];
    const along = (roleId) => name ? thingsAlong(roleId, name, index) : [];
    const status = along(SOURCE_STATUS_ROLE)[0];
    const inForce = value ?? figureNamedBy(along(FALLS_BACK_TO_ROLE)[0], thing, index);
    return {
      thingId: thing.Id,
      inputId: name?.Id,
      words: wordingIn(declared[PROPERTY_NAME_WORDING]) ?? void 0,
      explanation: wordingIn(declared.explanation) ?? void 0,
      unit: unitWords(along(MEASURED_IN_ROLE)[0], index),
      sourceStatus: status && wordsOf(status, index),
      isUnsourced: status !== void 0 && status.Id === thingIdBoundBy(UNSOURCED_ROLE, index),
      sources: along(RESTS_ON_ROLE).map((source) => sourceNamed(source, index)),
      lowest: numberOrNone(declared.lowest),
      highest: highestFor(numberOrNone(figureNamedBy(along(HIGHEST_HELD_BY_ROLE)[0], thing, index)), inForce, numberOrNone(declared.highest)),
      step: numberOrNone(declared.stepSize),
      value,
      inForce,
      isStated: statedProperties(thing)[property] != null && !type?.startsWith(WORKED_OUT_TYPE),
      isWhole: type === "vos.LongInteger",
      isYesOrNo: type === "vos.Boolean",
      isEditable: name !== void 0 && maySubmitterSet(name.Id, index)
    };
  }
  function inputBehind(thing, property, index) {
    const own = inputOn(thing, property, index);
    if (own.isEditable) return own;
    const readAlong = effectiveDerivedDefinitions(thing, index)[property]?.ReadsAlong ?? [];
    const settable = readAlong.flatMap(({ Path, Term }) => thingsAlongPath(thing, Path, index).map((holder) => inputOn(holder, Term, index))).filter((input) => input.isEditable);
    return settable.length === 1 ? settable[0] : own;
  }
  function choiceOn(thing, predicateId, index) {
    const chosenBy = (holderId) => thingsRelatedTo(holderId, predicateId, index)[0]?.Id;
    const holders = [thing.Id, ...kindsNearestFirst(thing.Id, index)];
    const holder = holders.find((holderId) => chosenBy(holderId) !== void 0);
    return {
      thingId: thing.Id,
      inputId: predicateId,
      chosenId: holder && chosenBy(holder),
      isStated: holder === thing.Id,
      isEditable: maySubmitterSet(predicateId, index)
    };
  }
  function kindsNearestFirst(thingId, index) {
    const reached = /* @__PURE__ */ new Set([thingId]);
    for (const id of reached) index.isParents.get(id)?.forEach((kindId) => reached.add(kindId));
    return [...reached].slice(1);
  }
  function highestFor(room, inForce, highest) {
    if (room === void 0) return highest;
    return Math.min(highest ?? Infinity, Math.max(room, numberOrNone(inForce) ?? room));
  }
  function figureNamedBy(name, thing, index) {
    const property = name && effectiveProperties(name, index)[NAMED_PROPERTY];
    return typeof property === "string" ? effectiveProperties(thing, index)[property] ?? null : null;
  }
  function thingsAlong(roleId, from, index) {
    const predicateId = thingIdBoundBy(roleId, index);
    return predicateId ? thingsRelatedTo(from.Id, predicateId, index) : [];
  }
  function wordsOf(thing, index) {
    return wordingIn(effectiveProperties(thing, index)[PROPERTY_NAME_WORDING]) ?? void 0;
  }
  function unitWords(unit, index) {
    const drawnAsNone = [NUMBER_WITHOUT_UNIT_ROLE, YES_OR_NO_ROLE].some((roleId) => thingIdBoundBy(roleId, index) === unit?.Id);
    return unit && !drawnAsNone ? wordsOf(unit, index) : void 0;
  }
  function sourceNamed(source, index) {
    const { title, address } = effectiveProperties(source, index);
    return {
      title: typeof title === "string" ? title : source.Name,
      address: typeof address === "string" ? address : void 0
    };
  }
  function maySubmitterSet(inputId, index) {
    const adjustableBy = thingIdBoundBy(ADJUSTABLE_BY_ROLE, index);
    const submitter = thingIdBoundBy(SUBMITTER_ROLE, index);
    return adjustableBy !== void 0 && submitter !== void 0 && thingsRelatedTo(inputId, adjustableBy, index).some((allowed) => allowed.Id === submitter);
  }
  function numberOrNone(value) {
    return typeof value === "number" && Number.isFinite(value) ? value : void 0;
  }

  // vos.Tendril/src/api/pageSelector.ts
  var NAVIGATION_AND_SETTINGS = {
    ids: [PAGE_ROLE_ID, DISPLAY_SETTINGS_ROLE_ID, PREDICATE_ROLE_ID],
    boundTypes: [PAGE_ROLE_ID],
    boundArchetypes: [DISPLAY_SETTINGS_ROLE_ID],
    names: [IS_PREDICATE, BINDS_PREDICATE_NAME],
    includeLaterMatches: true
  };
  var UNBOUNDED_DEPTH = 2147483647;
  var IDENTIFIER = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  var hasTheShapeOfAnIdentifier = (reference) => IDENTIFIER.test(reference);
  function ruleFor(predicate, direction, depth) {
    const followed = direction === "in" ? "incoming" : "outgoing";
    return { predicate, direction: followed, depth };
  }
  function widgetBindings(widget) {
    switch (widget.type) {
      case "kpi":
        return [widget.value, widget.delta, widget.spark, widget.sparkBaseline, widget.origin];
      case "funnel":
        return widget.stages.flatMap((stage) => [stage.count, stage.drill]);
      case "bullet":
        return widget.rows.map((row) => row.value);
      case "table":
        return [widget.rows];
      case "listDetail":
        return [widget.rows, ...widget.detail.flatMap((field) => {
          if ("figures" in field) return Object.values(field.figures);
          return "rows" in field ? [field.rows] : [];
        })];
      case "gantt":
        return [widget.rows];
      case "leaderboard":
        return [widget.entities];
      case "verdict":
        return widget.rows.map((row) => row.verdicts);
      case "working":
        return widget.rows.flatMap((row) => [row.value, row.working]);
      case "exceptionBar":
        return widget.buckets.map((bucket) => bucket.value);
      case "rangeBar":
        return [
          ...[widget.months, widget.annual].flatMap((period) => period ? [
            period.recordedHigh,
            period.designHigh,
            period.averageHigh,
            period.mean,
            period.averageLow,
            period.designLow,
            period.recordedLow
          ] : []),
          ...(widget.bands ?? []).flatMap((band) => [band.from, band.to])
        ];
      case "boxPlot":
        return [
          ...[widget.months, widget.annual].flatMap((period) => period ? [period.whiskerLow, period.boxLow, period.median, period.boxHigh, period.whiskerHigh] : []),
          ...(widget.bands ?? []).flatMap((band) => [band.from, band.to])
        ];
      case "depthProfile":
        return [widget.rows];
      case "pie":
        return [widget.rows];
      case "shareBoxes":
        return [widget.rows];
      case "checkList":
        return [widget.rows, reasonsOn(void 0, widget.reasons)];
      case "criteriaList":
        return [widget.rows, widget.judged];
      case "polarShares":
        return [widget.counts, widget.cells];
      case "densityGrid":
        return [widget.cells, widget.coverage, ...(widget.outlines ?? []).map((outline) => outline.shape)];
      case "gridMap":
        return [
          widget.grid,
          widget.outline,
          widget.over?.grid,
          widget.over?.atLeast,
          widget.point?.latitude,
          widget.point?.longitude,
          ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to])
        ];
      case "placesMap":
        return [
          widget.outline,
          ...(widget.circles ?? []).map((circle) => circle.rows),
          ...(widget.places ?? []).map((place) => place.rows),
          ...[...widget.outlines ?? [], ...widget.lines ?? [], ...widget.plots ?? []].map((drawn) => drawn.rows),
          widget.arrow?.fromDegrees,
          widget.zones?.rows,
          widget.zones?.uses,
          widget.zones?.limitsStated
        ];
      case "profileLine":
        return [widget.profile, widget.span?.from, widget.span?.to];
      case "raisedSurface":
        return [widget.surface];
      case "lineSeries":
        return [
          ...widget.series.map((entry) => entry.value),
          ...(widget.bands ?? []).flatMap((band) => [band.from, band.to])
        ];
      case "columns":
      case "historyTable":
        return widget.series.map((entry) => entry.value);
      case "monthStrip":
        return [
          widget.value,
          widget.low,
          widget.note?.value,
          widget.bearing?.rows,
          widget.monthWords?.rows,
          ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to])
        ];
      case "overlayMap":
        return [
          widget.outline,
          widget.classTint?.value,
          widget.bearingLines?.speed,
          widget.bearingLines?.bearing.rows,
          widget.leaningDrops?.value,
          widget.arcDisc?.value,
          widget.arcDisc?.arc.rows,
          widget.monthWords?.rows,
          ...(widget.classTint?.classes ?? []).flatMap((entry) => [entry.from, entry.to])
        ];
      case "heatmap":
        return [
          widget.value,
          widget.sun?.rows,
          ...(widget.classes ?? []).flatMap((entry) => [entry.from, entry.to])
        ];
      case "stackedShares":
        return [
          ...widget.classes.flatMap((entry) => [entry.share, typeof entry.colour === "object" ? entry.colour : void 0, entry.annual]),
          widget.counted?.counts,
          widget.counted?.annual,
          widget.counted?.groups
        ];
      case "divergingBar":
        return [widget.up.value, widget.up.threshold, widget.down.value, widget.down.threshold];
      case "smallMultiples":
        return [widget.bars.value, widget.line.value, widget.band?.from, widget.band?.to];
      case "action":
        return [
          widget.rows,
          widget.writes.choicesFrom?.from,
          widget.decided?.rows,
          widget.changesSincePromotion?.follows,
          ...[...widget.asks ?? [], ...widget.writes.choices.flatMap((choice) => choice.asks ?? [])].map((field) => field.options)
        ];
      case "form":
        return widget.fields.map((field) => field.options);
      case "inputs":
        return widget.fields.flatMap((field) => "predicate" in field ? [thingOfField(field), thingOfField({ ...field, via: [...field.via ?? [], { predicate: field.predicate }] }), field.choicesFrom] : [thingOfField(field)]);
    }
  }
  function thingOfField({ thing, via = [] }) {
    return { kind: "related", thing, via, identifier: true };
  }
  function reasonsOn(thing, states = []) {
    return { kind: "verdict", thing, states: states.map((state) => ({ state })) };
  }
  var isWrittenOut = (nested) => !!nested;
  function partsOf(binding) {
    const inner = [];
    if (binding.kind === "ratio") inner.push(binding.numerator, binding.denominator);
    if (binding.kind === "latest") inner.push(binding.series);
    if (binding.kind === "history") {
      for (const step of binding.steps)
        for (const parameter of [step.percentile, step.from, step.to, step.threshold])
          if (typeof parameter === "object") inner.push(parameter);
    }
    return inner.filter(isWrittenOut);
  }
  function columnsOf(binding) {
    if (!("computed" in binding)) return [];
    return (binding.computed ?? []).map((column) => column?.value).filter(isWrittenOut);
  }
  function withNested(binding) {
    return [binding, ...[...partsOf(binding), ...columnsOf(binding)].flatMap(withNested)];
  }
  var REQUIRED_PARTS = {
    funnel: ["stages"],
    bullet: ["rows"],
    listDetail: ["label", "detail"],
    verdict: ["rows"],
    working: ["rows"],
    exceptionBar: ["buckets"],
    lineSeries: ["series"],
    columns: ["series"],
    historyTable: ["series"],
    monthStrip: ["value"],
    placesMap: ["outline"],
    stackedShares: ["classes"],
    divergingBar: ["up", "down"],
    smallMultiples: ["bars", "line"],
    action: ["writes", "writes.choices"],
    form: ["fields"],
    inputs: ["fields"]
  };
  function isWritten(widget, part) {
    let held2 = widget;
    for (const name of part.split(".")) held2 = held2?.[name];
    if (held2 === void 0 || held2 === null) return false;
    return !Array.isArray(held2) || held2.every((entry) => entry !== void 0 && entry !== null);
  }
  function missingPartsOf(widget) {
    const missing = [];
    for (const part of REQUIRED_PARTS[widget.type] ?? []) {
      const insideAMissingPart = missing.some((outer) => part.startsWith(`${outer}.`));
      if (!insideAMissingPart && !isWritten(widget, part)) missing.push(part);
    }
    return missing;
  }
  var bound = (bindings) => bindings.filter((binding) => !!binding);
  var wordedSlots = (widget) => (widget.figures ?? []).flatMap((figure) => [figure.value, figure.months?.atOrAbove, figure.months?.below]);
  function slotsOf(widget) {
    if (missingPartsOf(widget).length > 0) return [];
    const tagged = (widget.overlayTag ?? []).flatMap((sentence) => sentence.figures.map((figure) => figure.value));
    return bound([...widgetBindings(widget) ?? [], ...wordedSlots(widget), ...tagged]);
  }
  function slotsDrawnInAChat(widget) {
    if (!isShownOnlyInTheConsole(widget.type)) return slotsOf(widget);
    return missingPartsOf(widget).length > 0 ? [] : bound(wordedSlots(widget));
  }
  function bindingsOf(widget) {
    return slotsOf(widget).flatMap(withNested);
  }
  function slotsOfCard(card) {
    if (!card) return [];
    const figures = [card.detail, card.secondDetail].flatMap((detail) => detail?.figures ?? []);
    return bound([card.reading, ...figures.map((figure) => figure?.value), card.tick, card.waiting]);
  }
  function slotsOfSpecification(specification) {
    return specification.sections.flatMap((section) => [
      ...section.widgets.flatMap(slotsOf),
      ...section.backdrop ? slotsOf(section.backdrop) : [],
      ...slotsOfCard(section.card)
    ]);
  }
  function specificationBindings(specification) {
    return slotsOfSpecification(specification).flatMap(withNested);
  }
  function detailWalks(relations) {
    if (!relations?.length) return [];
    return relations.flatMap((relation) => {
      const step = { predicate: relation.predicate, direction: relation.direction };
      const below = detailWalks(relation.relations);
      return below.length ? below.map((path) => [step, ...path]) : [[step]];
    });
  }
  function bindingWalk(binding) {
    if (binding.kind === "origin") return [...binding.via ?? [], ...binding.source?.via ?? []];
    return "via" in binding && binding.via || [];
  }
  function walksWithin(binding, reachedBy) {
    const startsAtAThingItNames = "thing" in binding && !!binding.thing && binding.thing !== SCOPE_REFERENCE;
    const own = bindingWalk(binding);
    const walk = [...startsAtAThingItNames ? [] : reachedBy, ...own];
    return [
      ...own.length > 0 ? [walk] : [],
      ...partsOf(binding).flatMap((part) => walksWithin(part, reachedBy)),
      ...columnsOf(binding).flatMap((column) => walksWithin(column, walk))
    ];
  }
  function walksToTheRowsOfDetails(specification) {
    const widgets = specification.sections.flatMap((section) => section.widgets).filter((widget) => missingPartsOf(widget).length === 0);
    return new Map(widgets.flatMap((widget) => widget.type === "listDetail" ? widget.detail.flatMap((field) => "rows" in field ? [[field.rows, bindingWalk(widget.rows)]] : []) : []));
  }
  function specificationWalks(specification) {
    const reachedBy = walksToTheRowsOfDetails(specification);
    const fromBindings = slotsOfSpecification(specification).flatMap((slot) => walksWithin(slot, reachedBy.get(slot) ?? []));
    return [...fromBindings, ...detailWalks(specification.detail?.relations), ...walksFromChoicesToTheirStates(specification)];
  }
  function walksFromChoicesToTheirStates(specification) {
    return choicesDrawnFromTheModel(specification).flatMap(({ offeredIn }) => offeredIn ? [[{ predicate: offeredIn }]] : []);
  }
  function scopeRules(specification) {
    const seen = /* @__PURE__ */ new Set();
    const rules = [];
    for (const binding of specificationBindings(specification)) {
      const scope = "scope" in binding ? binding.scope : void 0;
      if (!scope) continue;
      const key = `${scope.viaPredicate}:${scope.direction ?? "out"}`;
      if (seen.has(key)) continue;
      seen.add(key);
      rules.push(ruleFor(scope.viaPredicate, scope.direction, UNBOUNDED_DEPTH));
    }
    return rules;
  }
  function walkRules(walks) {
    const deepest = walks.reduce((longest, walk) => Math.max(longest, walk.length), 0);
    const rules = [];
    for (let position = 0; position < deepest; position++) {
      const seen = /* @__PURE__ */ new Set();
      for (const walk of walks) {
        const step = walk[position];
        if (!step) continue;
        const key = `${step.predicate}:${step.direction ?? "out"}`;
        if (seen.has(key)) continue;
        seen.add(key);
        rules.push(ruleFor(step.predicate, step.direction, 1));
      }
    }
    return rules;
  }
  function sourceRules(sources) {
    if (!sources) return [];
    return [
      { predicateRole: sources.coverage, direction: "incoming", depth: 1 },
      { predicateRole: sources.source, direction: "outgoing", depth: 1 },
      { predicateRole: sources.variable, direction: "outgoing", depth: 1 },
      { predicateRole: sources.licence, direction: "outgoing", depth: 1 }
    ];
  }
  var READS_ITS_TYPE_LOCALLY = /* @__PURE__ */ new Set(["thingList", "aggregate", "stateList"]);
  function listedTypes(specification, scopeId) {
    const types = /* @__PURE__ */ new Set();
    for (const binding of specificationBindings(specification)) {
      if (binding.kind === "compareEntities" && specification.compare) types.add(specification.compare.archetype);
      if (!READS_ITS_TYPE_LOCALLY.has(binding.kind)) continue;
      const archetype = "archetype" in binding ? binding.archetype : void 0;
      if (!archetype) continue;
      const narrowed = "scope" in binding && !!binding.scope || binding.kind === "thingList" && !!binding.via?.length;
      if (!narrowed || scopeId === null) types.add(archetype);
    }
    return types;
  }
  function drawnTypes(specification, scopeId) {
    return [.../* @__PURE__ */ new Set([...specification.compare ? [specification.compare.archetype] : [], ...listedTypes(specification, scopeId)])];
  }
  function namedThings(specification) {
    const referenced = /* @__PURE__ */ new Set();
    for (const binding of specificationBindings(specification)) {
      const thing = "thing" in binding ? binding.thing : void 0;
      if (thing && thing !== SCOPE_REFERENCE) referenced.add(thing);
    }
    return [...referenced].filter(hasTheShapeOfAnIdentifier);
  }
  function subscriptionForSpecification(specification, scopeId, alsoRead = []) {
    const named = namedThings(specification);
    const edits = takesEdits(specification);
    const namesInputs = edits || offersLevers(specification);
    const sources = specification.sources;
    const traverse = [
      ...scopeRules(specification),
      ...walkRules(specificationWalks(specification)),
      ...sourceRules(sources),
      ...predicatesACorrectionReplacesAlong(specification).map((predicate) => ruleFor(predicate, "out", 1)),
      ...edits ? FOLLOWED_FROM_AN_INPUT.map((predicateRole) => ({ predicateRole, direction: "outgoing", depth: 1 })) : [],
      ...namesInputs ? [ruleFor(NAMES_PROPERTY_OF_PREDICATE, "out", 1)] : [],
      ruleFor(BINDS_PREDICATE_NAME, "out", 1)
    ];
    const predicates = [
      ...traverse.flatMap((rule) => rule.predicate ? [rule.predicate] : []),
      ...predicatesAPressRelatesAlong(specification),
      ...predicatesAnAdditionRelatesAlong(specification)
    ];
    return {
      ids: [.../* @__PURE__ */ new Set([
        ...NAVIGATION_AND_SETTINGS.ids,
        ...scopeId ? [scopeId] : [],
        ...named,
        ...predicates.filter(hasTheShapeOfAnIdentifier),
        ...thingsAPressSendsByName(specification).filter(hasTheShapeOfAnIdentifier),
        ...namesInputs ? [PROPERTY_NAME_ROLE] : [],
        ...edits ? [...FOLLOWED_FROM_AN_INPUT, ...RECOGNISED_BESIDE_AN_INPUT] : [],
        ...sources ? [sources.coverage, sources.source, sources.variable, sources.licence] : [],
        ...alsoRead
      ])],
      boundTypes: [...NAVIGATION_AND_SETTINGS.boundTypes, ...namesInputs ? [PROPERTY_NAME_ROLE] : []],
      boundArchetypes: NAVIGATION_AND_SETTINGS.boundArchetypes,
      typeIds: drawnTypes(specification, scopeId).filter(hasTheShapeOfAnIdentifier),
      names: [.../* @__PURE__ */ new Set([
        ...NAVIGATION_AND_SETTINGS.names,
        ...predicates.filter((predicate) => !hasTheShapeOfAnIdentifier(predicate))
      ])],
      includeLaterMatches: true,
      includeObservations: true,
      traverse
    };
  }
  function selectionReadOnce(specification, scopeIds) {
    const named = scopeIds.filter((scopeId) => scopeId !== null);
    const selector = subscriptionForSpecification(specification, null, named);
    const isReadAcrossAll = named.length === 0 || named.length < scopeIds.length;
    const listed = listedTypes(specification, isReadAcrossAll ? null : named[0]);
    return {
      ...selector,
      typeIds: isReadAcrossAll ? selector.typeIds : selector.typeIds.filter((type) => listed.has(type)),
      includeLaterMatches: false,
      includeObservations: false
    };
  }
  function choicesDrawnFromTheModel(specification) {
    return specification.sections.flatMap((section) => section.widgets).filter((widget) => missingPartsOf(widget).length === 0).flatMap((widget) => widget.type === "action" && widget.writes.choicesFrom ? [widget.writes.choicesFrom] : []);
  }
  function predicatesAPressRelatesAlong(specification) {
    return choicesDrawnFromTheModel(specification).map(({ predicate }) => predicate);
  }
  var predicatesAmong = (fields) => Object.values(fields ?? {}).flatMap((writtenTo) => "predicate" in writtenTo ? [writtenTo.predicate] : []);
  function predicatesACorrectionReplacesAlong(specification) {
    const followed = specification.sections.flatMap((section) => section.widgets).filter((widget) => missingPartsOf(widget).length === 0).flatMap((widget) => widget.type === "action" ? widget.writes.choices.flatMap((choice) => predicatesAmong(choice.changes?.fields)) : []);
    return [...new Set(followed)];
  }
  function predicatesAnAdditionRelatesAlong(specification) {
    return specification.sections.flatMap((section) => section.widgets).flatMap((widget) => widget.type === "form" ? widget.writes?.adds ?? [] : []).flatMap(({ fields, relates = [] }) => [...predicatesAmong(fields), ...relates.map(({ predicate }) => predicate)]);
  }
  function thingsAPressSendsByName(specification) {
    return specification.sections.flatMap((section) => section.widgets).filter((widget) => missingPartsOf(widget).length === 0).flatMap((widget) => widget.type === "action" ? widget.writes.choices.flatMap((choice) => {
      const route = choice.via ?? widget.writes.via;
      return choice.target && route && !isPlatformRoute(route) ? [choice.target] : [];
    }) : []);
  }
  function takesEdits(specification) {
    return specification.sections.flatMap((section) => section.widgets).some((widget) => widget.type === "inputs" || widget.type === "shareBoxes" || widget.type === "checkList" || widget.type === "table" && widget.columns?.some((column) => column.editable));
  }
  function offersLevers(specification) {
    return specificationBindings(specification).some((binding) => binding.kind === "verdict" && binding.states.some((state) => !!state.levers));
  }

  // vos.Tendril/src/api/stateQuery.ts
  function thingsInStatePath(stateName, narrowing) {
    const path = `/api/states/${encodeURIComponent(stateName)}/things`;
    if (!narrowing) return path;
    const asked = [];
    const ask = (name, value) => asked.push(`${name}=${asInAForm(value)}`);
    if (narrowing.alsoIn?.length) ask("alsoIn", narrowing.alsoIn.join(","));
    if (narrowing.notIn?.length) ask("notIn", narrowing.notIn.join(","));
    if (narrowing.type) ask("type", narrowing.type);
    if (narrowing.within) ask("within", narrowing.within);
    if (narrowing.thing) ask("thing", narrowing.thing);
    if (narrowing.includeArchetypes) ask("includeArchetypes", "true");
    if (narrowing.limit !== void 0) ask("limit", String(narrowing.limit));
    if (narrowing.properties?.length) ask("properties", narrowing.properties.join(","));
    if (narrowing.countOnly) ask("countOnly", "true");
    return asked.length ? `${path}?${asked.join("&")}` : path;
  }
  function asInAForm(value) {
    return encodeURIComponent(value).replace(/%20/g, "+").replace(/[!'()~]/g, (kept) => `%${kept.charCodeAt(0).toString(16).toUpperCase()}`);
  }

  // vos.Tendril/src/design/bindingKinds.ts
  var EVERY_BINDING_KIND = {
    const: true,
    stateCount: true,
    stateList: true,
    thingList: true,
    aggregate: true,
    property: true,
    related: true,
    value: true,
    stateOf: true,
    verdict: true,
    working: true,
    origin: true,
    ratio: true,
    compareEntities: true,
    timeseries: true,
    latest: true,
    service: true,
    history: true
  };
  var BINDING_KINDS = Object.keys(EVERY_BINDING_KIND);

  // vos.Tendril/src/utils/gridValue.ts
  var MOST_CELLS_A_MAP_DRAWS = 1e4;
  var GRID_NUMBERS = ["originLatitude", "originLongitude", "cellSizeMetres", "latitudeStepDegrees", "longitudeStepDegrees"];
  function gridOf(value) {
    if (value === null || typeof value !== "object" || Array.isArray(value)) return null;
    const held2 = value;
    if (GRID_NUMBERS.some((name) => typeof held2[name] !== "number" || !Number.isFinite(held2[name]))) return null;
    if (held2.latitudeStepDegrees <= 0 || held2.longitudeStepDegrees <= 0) return null;
    const { rows, columns, values } = held2;
    if (!Number.isInteger(rows) || !Number.isInteger(columns) || rows < 1 || columns < 1) return null;
    if (!Array.isArray(values) || values.length !== rows * columns) return null;
    if (!values.every((cell) => cell === null || typeof cell === "number" && Number.isFinite(cell))) return null;
    return held2;
  }
  function cellsIn(grid) {
    return grid.rows * grid.columns;
  }

  // vos.Tendril/src/design/geoJsonDrawing.ts
  var GEOJSON_DRAWN_IN = {
    kpi: null,
    funnel: null,
    bullet: null,
    table: null,
    listDetail: null,
    gantt: null,
    leaderboard: null,
    verdict: null,
    working: null,
    exceptionBar: null,
    rangeBar: null,
    boxPlot: null,
    depthProfile: null,
    polarShares: null,
    pie: null,
    inputs: null,
    shareBoxes: null,
    checkList: null,
    criteriaList: null,
    densityGrid: "chartUnits",
    gridMap: "map",
    placesMap: "map",
    profileLine: null,
    raisedSurface: null,
    lineSeries: null,
    columns: null,
    historyTable: null,
    monthStrip: null,
    overlayMap: "map",
    heatmap: null,
    stackedShares: null,
    divergingBar: null,
    smallMultiples: null,
    action: null,
    form: null
  };

  // vos.Tendril/src/design/rowKind.ts
  function rowsBindingOf(widget) {
    switch (widget.type) {
      case "table":
      case "listDetail":
      case "gantt":
      case "action":
        return widget.rows;
      case "leaderboard":
        return widget.entities;
      case "funnel":
        return widget.stages.find((stage) => stage.drill)?.drill;
      default:
        return void 0;
    }
  }
  function rowKindOf(rows, compareKind) {
    if (!rows) return void 0;
    if (rows.kind === "stateList" || rows.kind === "thingList") return rows.archetype;
    if (rows.kind === "compareEntities") return compareKind;
    return void 0;
  }

  // vos.Tendril/src/design/unboundSlots.ts
  function unboundSlots(widget) {
    switch (widget.type) {
      case "kpi":
      case "heatmap":
        return widget.value ? [] : ["value"];
      case "table":
      case "listDetail":
      case "gantt":
      case "action":
      case "depthProfile":
      case "pie":
      case "shareBoxes":
      case "checkList":
        return widget.rows ? [] : ["rows"];
      case "criteriaList":
        return [widget.rows ? null : "rows", widget.judged ? null : "judged"].filter((slot) => slot !== null);
      case "leaderboard":
        return widget.entities ? [] : ["entities"];
      case "densityGrid":
        return widget.cells ? [] : ["cells"];
      case "gridMap":
        return widget.grid ? [] : ["grid"];
      case "placesMap":
        return widget.outline ? [] : ["outline"];
      case "profileLine":
        return widget.profile ? [] : ["profile"];
      case "raisedSurface":
        return widget.surface ? [] : ["surface"];
      case "columns":
      case "historyTable":
        return widget.series?.length && widget.series.every((entry) => entry.value) ? [] : ["series"];
      case "monthStrip":
        return widget.value ? [] : ["value"];
      case "polarShares":
        return [widget.counts || widget.shareKey ? null : "counts", widget.cells ? null : "cells"].filter((slot) => slot !== null);
      case "rangeBar":
      case "boxPlot":
        return widget.months ? [] : ["months"];
      case "divergingBar":
        return [widget.up ? null : "up", widget.down ? null : "down"].filter((slot) => slot !== null);
      case "smallMultiples":
        return [widget.bars ? null : "bars", widget.line ? null : "line"].filter((slot) => slot !== null);
      default:
        return [];
    }
  }

  // vos.Tendril/src/design/designFindings.ts
  function designFindingSentence(finding, language) {
    return instance.t(`designFinding.${finding.code}`, {
      named: finding.named ?? "",
      ns: TENDRIL_NAMESPACE,
      lng: language,
      ...TENDRIL_SENTENCE_OPTIONS
    });
  }
  var NUMBER_TYPES = /* @__PURE__ */ new Set([
    "vos.Integer",
    "vos.LongInteger",
    "vos.Double",
    "vos.Float",
    "vos.Decimal",
    "vos.DerivedDecimal",
    "vos.DerivedInteger",
    "vos.DecimalExpression"
  ]);
  var RANKED_AS_A_NUMBER = /* @__PURE__ */ new Set([...NUMBER_TYPES, "vos.Boolean"]);
  function candidatesFor(reference, candidates) {
    const { source, name } = propertyReference(reference);
    return candidates.filter((candidate) => source === void 0 ? candidate.name === name : candidate.reference === reference);
  }
  function candidateFor(reference, candidates) {
    const matching = candidatesFor(reference, candidates ?? []);
    return matching.length === 1 ? matching[0] : void 0;
  }
  function comparesAsANumber(property) {
    return property.declaredType !== void 0 ? RANKED_AS_A_NUMBER.has(property.declaredType) : property.numeric || typeof property.example !== "string";
  }
  var UNBOUNDED_TEXT = 80;
  var WORD_THE_NAVIGATION_DROPS = "Dashboard";
  function kindOf(binding, context, rowKind) {
    if (binding.kind === "thingList") return binding.archetype;
    const path = "via" in binding ? binding.via : void 0;
    if (path && path.length > 0) return path[path.length - 1].archetype;
    if ("archetype" in binding && binding.archetype) return binding.archetype;
    if (binding.kind === "compareEntities") return context.compareKind;
    if ("thing" in binding && binding.thing && binding.thing !== "$scope") return void 0;
    return rowKind ?? context.compareKind;
  }
  function kindHoldingTheStates(binding, kind) {
    const selectsMembersOfTheState = binding.kind === "stateCount" || binding.kind === "stateList";
    return selectsMembersOfTheState ? binding.archetype : kind;
  }
  function bindingsOf2(node, rowKind, underOptions, found) {
    if (Array.isArray(node)) {
      for (const entry of node) bindingsOf2(entry, rowKind, underOptions, found);
      return;
    }
    if (!node || typeof node !== "object") return;
    const held2 = node;
    const isBinding = typeof held2.kind === "string" && BINDING_KINDS.includes(held2.kind);
    if (isBinding) {
      const binding = held2;
      found.push({ binding, rowKind, underOptions });
      const rowKindWithin = binding.kind === "stateList" || binding.kind === "thingList" ? binding.archetype : binding.kind === "compareEntities" ? void 0 : rowKind;
      for (const [key, value] of Object.entries(held2)) {
        if (key === "computed") bindingsOf2(value, rowKindWithin, underOptions, found);
        else bindingsOf2(value, rowKind, underOptions, found);
      }
      return;
    }
    for (const [key, value] of Object.entries(held2)) bindingsOf2(value, rowKind, underOptions || key === "options", found);
  }
  function namedStatesOf(binding) {
    const named = [];
    if ("state" in binding && binding.state) named.push(binding.state);
    if ("excludeState" in binding && binding.excludeState) named.push(binding.excludeState);
    if ("inState" in binding && binding.inState) named.push(binding.inState);
    if (binding.kind === "stateOf") named.push(...binding.states);
    if (binding.kind === "verdict") named.push(...binding.states.map((candidate) => candidate.state));
    return named;
  }
  function namedPropertiesOf(binding) {
    switch (binding.kind) {
      case "aggregate":
        return binding.property ? [binding.property] : [];
      case "history":
        return [binding.property, binding.pairedWith?.property].filter((name) => !!name);
      case "property":
      case "working":
      case "origin":
        return binding.property ? [binding.property] : [];
      case "timeseries":
        return [binding.happenedAt, ...binding.property ? [binding.property] : []];
      default:
        return [];
    }
  }
  function checkDesign(specification, name, context) {
    const findings = [];
    const refuse = (code, where, named) => findings.push({ severity: "refusal", code, ...where, ...named ? { named } : {} });
    const warn = (code, where, named) => findings.push({ severity: "warning", code, ...where, ...named ? { named } : {} });
    if (!specification.icon) refuse("pageWithoutAnIcon", {});
    else if (context.iconsTaken.has(specification.icon)) refuse("iconAlreadyTaken", {}, specification.icon);
    if (name.includes(WORD_THE_NAVIGATION_DROPS) || specification.title.includes(WORD_THE_NAVIGATION_DROPS)) refuse("nameCarriesDashboard", {}, name);
    if (specification.compare) {
      const { label, archetype } = specification.compare;
      if (!label) refuse("comparesWithoutALabel", {});
      if (!archetype) refuse("comparesWithoutAKind", {});
      else if (!context.isKind(archetype)) refuse("namesAnUnknownKind", {}, archetype);
    }
    const report = { refuse, warn };
    specification.sections.forEach((section, sectionIndex) => {
      if (section.backdrop) checkTheBindingsOf(section.backdrop, context, { section: sectionIndex }, report);
      section.widgets.forEach((widget, widgetIndex) => {
        const where = { section: sectionIndex, widget: widgetIndex };
        const rows = rowsBindingOf(widget);
        const rowKind = rowKindOf(rows, context.compareKind);
        for (const drawing of widget.overlays ?? []) {
          if (!OVERLAY_DRAWINGS.includes(drawing)) refuse("overlayNamesAnUnknownDrawing", where, drawing);
        }
        if (unboundSlots(widget).length > 0) warn("widgetBoundToNothing", where);
        if (widget.type === "table") checkTable(widget, rows, rowKind ? context.propertiesOf(rowKind) : void 0, where, report);
        if (widget.type === "leaderboard") checkLeaderboard(widget, context, where, report);
        const drawnChoices = widget.type === "action" ? widget.writes.choicesFrom : void 0;
        for (const predicate of [drawnChoices?.predicate, drawnChoices?.offeredIn]) {
          if (predicate !== void 0 && !context.isPredicate(predicate)) refuse("namesAnUnknownPredicate", where, predicate);
        }
        if (widget.type === "form" && widget.writes?.adds) checkTheAddition(widget.writes.adds, widget.fields, context, where, report);
        if (widget.type === "action") {
          for (const { changes, asks = [] } of widget.writes.choices) if (changes) checkTheChange(changes, asks, rowKind, context, where, report);
        }
        checkTheBindingsOf(widget, context, where, report, rowKind);
        if (widget.type === "placesMap") checkTheGroupsOf(widget, where, report);
        if (widget.type === "gridMap") {
          for (const grid of [widget.grid, widget.over?.grid]) if (grid) checkTheGridSize(grid, context, where, report);
        }
      });
    });
    return findings;
  }
  function checkTheBindingsOf(widget, context, where, report, rowKind) {
    const bindings = [];
    bindingsOf2(widget, rowKind, false, bindings);
    for (const held2 of bindings) {
      checkTheKindsAndPredicatesNamed(held2.binding, context, where, report);
      checkTheStatesAndPropertiesNamed(held2, context, where, report);
    }
    if (GEOJSON_DRAWN_IN[widget.type] === "map") {
      for (const { binding } of bindings) {
        const property = propertyOfTheValue(binding, context);
        if (property?.declaredType === CHART_SHAPE_TYPE) report.refuse("mapReadsAChartShape", where, property.name);
      }
    }
    if ((widget.type === "gridMap" || widget.type === "placesMap" || widget.type === "overlayMap") && widget.outline && widget.outline.kind !== "value")
      report.refuse("mapOutlineIsNotAValue", where);
  }
  function checkTheAddition(adds, asked, context, where, report) {
    if (!context.isKind(adds.archetype)) report.refuse("namesAnUnknownKind", where, adds.archetype);
    if (!asked.some(({ key }) => key === adds.nameFrom)) report.refuse("writesAFieldItDoesNotAsk", where, adds.nameFrom);
    checkTheWrittenFields(adds.fields, asked, adds.archetype, context, where, report);
    for (const { predicate } of adds.relates ?? []) if (!context.isPredicate(predicate)) report.refuse("namesAnUnknownPredicate", where, predicate);
  }
  function checkTheChange(changes, asked, rowKind, context, where, report) {
    checkTheWrittenFields(changes.fields ?? {}, asked, rowKind, context, where, report);
    if (rowKind) for (const { property } of changes.sets ?? []) checkTheProperty(property, rowKind, context, where, report);
  }
  function checkTheWrittenFields(fields, asked, kind, context, where, report) {
    const askedKeys = new Set(asked.map(({ key }) => key));
    for (const [key, writtenTo] of Object.entries(fields)) {
      if (!askedKeys.has(key)) report.refuse("writesAFieldItDoesNotAsk", where, key);
      if ("predicate" in writtenTo) {
        if (!context.isPredicate(writtenTo.predicate)) report.refuse("namesAnUnknownPredicate", where, writtenTo.predicate);
      } else if (kind) checkTheProperty(writtenTo.property, kind, context, where, report);
    }
  }
  function checkTheGroupsOf(widget, where, { refuse }) {
    const { groups = [], circles = [], places = [], outlines = [], lines = [], plots = [] } = widget;
    const listed = new Set(groups.map(({ key }) => key));
    for (const { group } of [...circles, ...places, ...outlines, ...lines, ...plots]) {
      if (group !== void 0 && !listed.has(group)) refuse("mapEntryNamesAnUnknownGroup", where, group);
    }
    if (places.some(({ markedAsEntrances, group }) => markedAsEntrances && group !== void 0)) refuse("entrancesInAMapGroup", where);
  }
  function propertyOfTheValue(binding, context) {
    if (binding.kind !== "value") return void 0;
    const kind = kindOf(binding, context, void 0);
    return kind ? candidateFor(binding.property, context.propertiesOf(kind)) : void 0;
  }
  function checkTheGridSize(binding, context, where, { warn }) {
    const grid = gridOf(propertyOfTheValue(binding, context)?.example);
    if (grid && cellsIn(grid) > MOST_CELLS_A_MAP_DRAWS) warn("gridOverTheMostAMapDraws", where, String(cellsIn(grid)));
  }
  function checkTable(widget, rows, rowProperties, where, { refuse, warn }) {
    if (widget.visibleRows === void 0) refuse("tableWithoutARowCap", where);
    const carried = /* @__PURE__ */ new Set([
      ...widget.columns.map((column) => column.key),
      ...rows && "computed" in rows ? (rows.computed ?? []).map((column) => column.key) : []
    ]);
    if (widget.sortKey && !carried.has(widget.sortKey)) refuse("sortKeyNoColumnCarries", where, widget.sortKey);
    if (!rowProperties) return;
    for (const key of widget.searchKeys ?? [])
      if (!carried.has(key) && candidatesFor(key, rowProperties).length === 0) refuse("searchKeyNoRowCarries", where, key);
    for (const column of widget.columns) {
      const property = candidateFor(column.key, rowProperties);
      if (typeof property?.example === "string" && property.example.length > UNBOUNDED_TEXT) warn("columnOnAnUnboundedValue", where, property.name);
    }
  }
  function checkLeaderboard(widget, context, where, { refuse }) {
    if (widget.entities?.kind !== "compareEntities" || !context.compareKind) return;
    const compared = context.propertiesOf(context.compareKind);
    for (const key of widget.entities.properties) {
      const property = candidateFor(key, compared);
      if (property && !comparesAsANumber(property)) refuse("comparedPropertyIsNotANumber", where, property.name);
    }
  }
  function checkTheKindsAndPredicatesNamed(binding, context, where, { refuse }) {
    if ("archetype" in binding && binding.archetype && !context.isKind(binding.archetype)) refuse("namesAnUnknownKind", where, binding.archetype);
    if ("scope" in binding && binding.scope && !context.isPredicate(binding.scope.viaPredicate)) refuse("namesAnUnknownPredicate", where, binding.scope.viaPredicate);
    if (!("via" in binding)) return;
    for (const step of binding.via ?? []) {
      if (step.predicate && !context.isPredicate(step.predicate)) refuse("namesAnUnknownPredicate", where, step.predicate);
      if (step.archetype && !context.isKind(step.archetype)) refuse("namesAnUnknownKind", where, step.archetype);
    }
  }
  function checkTheStatesAndPropertiesNamed({ binding, rowKind, underOptions }, context, where, { refuse, warn }) {
    const kind = kindOf(binding, context, rowKind);
    const holdingStates = kindHoldingTheStates(binding, kind);
    const namedStates = namedStatesOf(binding);
    const states = holdingStates && namedStates.length > 0 ? context.statesOf(holdingStates) : void 0;
    if (states) {
      for (const state of namedStates) if (!states.includes(state)) refuse("namesAnUnknownState", where, state);
    }
    if (kind) for (const property of namedPropertiesOf(binding)) checkTheProperty(property, kind, context, where, { refuse, warn });
    if (context.compareKind && !underOptions && (binding.kind === "stateCount" || binding.kind === "stateList") && !binding.scope) warn("stateBindingWithoutScope", where);
  }
  function checkTheProperty(property, kind, context, where, { refuse, warn }) {
    const { source, name } = propertyReference(property);
    if (context.holdsProperty(kind, property) === false) refuse("namesAnUnknownProperty", where, name);
    else if (source === void 0 && candidatesFor(name, context.propertiesOf(kind) ?? []).length > 1) warn("propertyTwoKindsDeclare", where, name);
  }

  // vos.Tendril/src/design/kindDeclarations.ts
  var NOT_OFFERED = /* @__PURE__ */ new Set(["name_prefix", "geometry", "footprint", "__geometry_envelope"]);
  function isOffered(name) {
    return !name.startsWith("__") && !NOT_OFFERED.has(name);
  }
  function kindNamed(kind, modelIndex) {
    return modelIndex.kindsByName.get(kind);
  }
  function kindWithId(kindId, modelIndex) {
    const kind = modelIndex.byId.get(kindId);
    return kind && modelIndex.archetypeIds.has(kind.Id) ? kind : void 0;
  }
  function propertiesOf(kindId, modelIndex) {
    const start = kindWithId(kindId, modelIndex);
    if (!start) return [];
    const example = thingsOfArchetype(kindId, modelIndex)[0];
    const offered = [];
    const seen = /* @__PURE__ */ new Set();
    const visited = /* @__PURE__ */ new Set();
    const queue = [start];
    while (queue.length > 0) {
      const declaring = queue.shift();
      if (visited.has(declaring.Id)) continue;
      visited.add(declaring.Id);
      for (const name of Object.keys(declaring.Properties)) {
        if (!isOffered(name) || seen.has(name)) continue;
        seen.add(name);
        for (const sourceId of sourcesOf(start, name, modelIndex)) {
          const source = modelIndex.byId.get(sourceId) ?? declaring;
          const reference = fullPath(sourceId, name);
          const declared = source.Properties[name];
          const value = example ? propertyValue(example, reference, modelIndex) ?? declared : declared;
          const declaredType = source.PropertyTypes?.[name];
          offered.push({
            name,
            reference,
            declaredBy: source.Name,
            example: value,
            numeric: declaredType !== void 0 ? NUMBER_TYPES.has(declaredType) : typeof value === "number" || typeof declared === "number",
            ...declaredType !== void 0 && { declaredType }
          });
        }
      }
      for (const parentId of modelIndex.isParents.get(declaring.Id) ?? []) {
        const parent = modelIndex.byId.get(parentId);
        if (parent) queue.push(parent);
      }
    }
    return offered;
  }
  function statesOf(ranges) {
    const names = new Set(ranges.OwnRanges.map((range) => range.Name));
    const walk = (sets) => {
      for (const set of sets) {
        for (const range of set.Ranges) names.add(range.Name);
        walk(set.Inherited ?? []);
      }
    };
    walk(ranges.InheritedRanges);
    return [...names].sort((a, b) => a.localeCompare(b));
  }

  // vos.Tendril/src/design/widgetTypes.ts
  var EVERY_WIDGET_TYPE = {
    kpi: true,
    funnel: true,
    bullet: true,
    table: true,
    listDetail: true,
    gantt: true,
    leaderboard: true,
    verdict: true,
    working: true,
    exceptionBar: true,
    rangeBar: true,
    boxPlot: true,
    depthProfile: true,
    polarShares: true,
    pie: true,
    inputs: true,
    shareBoxes: true,
    checkList: true,
    criteriaList: true,
    densityGrid: true,
    gridMap: true,
    placesMap: true,
    profileLine: true,
    raisedSurface: true,
    lineSeries: true,
    columns: true,
    historyTable: true,
    heatmap: true,
    stackedShares: true,
    divergingBar: true,
    smallMultiples: true,
    monthStrip: true,
    overlayMap: true,
    action: true,
    form: true
  };
  var WIDGET_TYPES = Object.keys(EVERY_WIDGET_TYPE);

  // vos.Tendril/src/design/kindHoldsProperty.ts
  function kindHoldsProperty(kindId, property, modelIndex) {
    if (!modelIndex.archetypeIds.has(kindId)) return void 0;
    const { source, name } = propertyReference(property);
    const waiting = [kindId];
    const seen = /* @__PURE__ */ new Set();
    while (waiting.length > 0) {
      const id = waiting.pop();
      if (seen.has(id)) continue;
      seen.add(id);
      const declaring = modelIndex.byId.get(id);
      if (!declaring) continue;
      const declares = Object.hasOwn(declaring.Properties, name) || declaring.DerivedProperties !== void 0 && Object.hasOwn(declaring.DerivedProperties, name);
      if (declares && (source === void 0 || source === id)) return true;
      waiting.push(...modelIndex.isParents.get(id) ?? []);
    }
    return false;
  }

  // vos.Tendril/src/design/publishedPageFindings.ts
  function checkAgainstPublishedPages(name, title, pages, replaced) {
    const findings = [];
    const replacedPage = replaced === void 0 ? void 0 : pages.find((page) => page.id === replaced);
    if (replacedPage && !replacedPage.designed) findings.push({ severity: "refusal", code: "replacesAPageTheSeedPublished", named: replacedPage.name });
    const asked = [name, title].filter((word) => !!word);
    for (const page of pages) {
      if (page.id === replaced) continue;
      if (asked.includes(page.name) || !!page.title && asked.includes(page.title)) findings.push({ severity: "refusal", code: "nameOrTitleHeldByAPage", named: page.name });
    }
    return findings;
  }

  // vos.Tendril/src/widgets/writeRequest.ts
  function chosen(entered, field) {
    const value = entered[field.key];
    if (Array.isArray(value)) return value.filter((name) => name.trim() !== "");
    if (field.kind === "lines") return (value ?? "").split("\n").map((line) => line.trim()).filter((line) => line !== "");
    return (value ?? "").trim() === "" ? [] : [String(value).trim()];
  }
  function nameOf(widget, row) {
    return String(row[widget.label ?? "name"] ?? row.id ?? "");
  }
  function complete(fields, entered) {
    return (fields ?? []).every((field) => field.optional || chosen(entered, field).length > 0);
  }
  function valueToSend(field, entered) {
    const chosenNames = chosen(entered, field);
    if (chosenNames.length === 0) return void 0;
    if (field.kind === "multichoice" || field.kind === "lines") return chosenNames;
    return field.kind === "number" ? Number(chosenNames[0]) : chosenNames[0];
  }
  function withValues(body, fields, entered) {
    for (const field of fields ?? []) {
      const value = valueToSend(field, entered);
      if (value !== void 0) body[field.key] = value;
    }
    return body;
  }
  function actionRequest(widget, row, choice, entered, route, reason) {
    const body = {};
    if (choice.act) body.view = choice.act;
    body.record = nameOf(widget, row);
    if (isPlatformRoute(route) && row.id !== void 0) body.recordId = String(row.id);
    if (reason) body.reason = reason;
    return withValues(body, asksOf(widget, choice), entered);
  }
  function asksOf(widget, choice) {
    return choice.asks ?? (choice.changes ? [] : widget.asks ?? []);
  }
  function offeredChoices(widget, drawn, wordsOf2) {
    const listed = widget.writes.choices;
    const drawnIds = new Set(drawn.map((row) => String(row.id ?? "")));
    const asListed = (choice) => ({ key: `listed:${listed.indexOf(choice)}`, choice });
    const fromTheModel = drawn.map((row) => {
      const drawnId = String(row.id ?? "");
      const replacing = listed.find((choice) => choice.target !== void 0 && choice.target === drawnId);
      return replacing ? { ...asListed(replacing), drawnId } : { key: drawnId, choice: { label: wordsOf2(row) }, drawnId };
    });
    const listedOnly = listed.filter((choice) => choice.target === void 0 || !drawnIds.has(choice.target)).map(asListed);
    return [...fromTheModel, ...listedOnly];
  }
  function statesOfferedIn(widget, drawn, index) {
    const offeredIn = widget.writes.choicesFrom?.offeredIn;
    if (!offeredIn) return [];
    const archetype = rowKindOf(widget.rows, void 0);
    return drawn.flatMap((row) => {
      const drawnId = String(row.id ?? "");
      return thingsRelatedTo(drawnId, offeredIn, index).map(({ Name: state }) => ({ drawnId, state, members: { kind: "stateList", state, archetype } }));
    });
  }
  function isOfferedOn(rowId, offered, states, members) {
    const own = members.filter((_, position) => states[position].drawnId === offered.drawnId);
    return own.length === 0 || own.some((rows) => rows.some((row) => String(row.id ?? "") === rowId));
  }
  function choiceLabelOf(drawn, language) {
    return wordsInLanguage(wordingIn(drawn[PROPERTY_NAME_WORDING]) ?? void 0, language) ?? String(drawn.name ?? "");
  }
  function routeFor(widget, offered) {
    if (offered.choice.via) return offered.choice.via;
    return offered.drawnId === void 0 ? widget.writes.via : void 0;
  }
  function stampOf(widget, offered) {
    const route = routeFor(widget, offered);
    return route && isPlatformRoute(route) ? void 0 : widget.writes.stamps;
  }
  function pressOf(widget, row, offered, entered, relationshipTypeOf2, thingNameOf) {
    const rowId = String(row.id ?? "");
    const writes = [];
    const route = routeFor(widget, offered);
    if (route) {
      const { target } = offered.choice;
      const reason = target && !isPlatformRoute(route) ? thingNameOf(target) : target;
      if (target && !reason) return { refusal: tendrilWord("choiceNamesNothing", { thing: target }) };
      writes.push({ write: "post", via: route, body: actionRequest(widget, row, offered.choice, entered, route, reason) });
    } else {
      const predicate = widget.writes.choicesFrom?.predicate ?? "";
      const relationshipType = relationshipTypeOf2(predicate);
      if (!relationshipType) return { refusal: tendrilWord("cannotRelate", { predicate }) };
      writes.push({ write: "relate", predicate: relationshipType.name, subjectId: rowId, predicateId: relationshipType.id, targetId: offered.drawnId });
    }
    const stamped = stampOf(widget, offered);
    if (stamped) writes.push({ write: "stamp", thingId: rowId, property: stamped });
    return { writes };
  }
  async function sendPress(writes, reads, wordRefusal) {
    let answer = {};
    try {
      for (const write of writes) {
        if (write.write === "post") {
          answer = await postToEndpoint(reads, write.via, write.body, wordRefusal);
          if (answer.error) return answer;
        } else if (write.write === "relate") {
          if (!reads.relate) return { error: tendrilWord("cannotRelate", { predicate: write.predicate }) };
          await reads.relate(write.subjectId, write.predicateId, write.targetId);
        } else if (reads.stampTime) {
          await reads.stampTime(write.thingId, write.property, /* @__PURE__ */ new Date());
        }
      }
    } catch (refused) {
      return { error: refused instanceof Error ? refused.message : String(refused) };
    }
    return answer;
  }
  function formRequest(widget, entered, act) {
    return withValues({ view: act }, widget.fields, entered);
  }

  // vos.Tendril/src/wording/originSentence.ts
  function originSentence(reads, saidBy) {
    const substituted = reads.replace(/\{(source|resolvedAt)\}/g, (_, placeholder) => (placeholder === "source" ? saidBy.source : saidBy.resolvedAt) ?? "");
    return substituted.replace(/\s{2,}/g, " ").trim();
  }

  // vos.Tendril/src/wording/figureReadings.ts
  function figureText(value, format, language) {
    if (typeof value === "string" && value !== "") return value;
    return formatNumberIn(typeof value === "number" ? value : null, format, language);
  }
  function answerWords(value, format, language) {
    if (typeof value === "number") return formatNumberIn(value, format, language);
    return typeof value === "string" && value !== "" ? value : null;
  }
  function originLines(rows) {
    return rows.filter((row) => ORIGIN_KINDS.includes(row.origin) && typeof row.reads === "string").map((row) => ({
      origin: row.origin,
      sentence: originSentence(row.reads, {
        source: typeof row.source === "string" ? row.source : null,
        resolvedAt: typeof row.resolvedAt === "string" ? row.resolvedAt : null
      })
    })).filter((line) => line.sentence !== "");
  }
  function verdictReadings(row, verdicts, language) {
    const candidates = row.verdicts.kind === "verdict" ? row.verdicts.states : [];
    return verdicts.map((verdict) => {
      const offered = Array.isArray(verdict.levers) ? verdict.levers : [];
      const wording = candidates.find((candidate) => candidate.state === verdict.state)?.levers;
      return {
        state: String(verdict.state),
        sentence: verdictSentence(
          typeof verdict.reads === "string" ? verdict.reads : "",
          { value: nullableNumber(verdict.value), target: nullableNumber(verdict.target), named: verdict.figures },
          language,
          row.format,
          row.unit
        ),
        levers: wording ? offered.map((lever) => leverReading(lever.direction === "raise" ? wording.raise : wording.lower, lever, language)) : []
      };
    }).filter((reading) => reading.sentence !== "");
  }
  function leverReading(wording, lever, language) {
    const [before, after] = wording.split("{term}", 2);
    const declaredName = wordsInLanguage(lever.words, language);
    return {
      lever,
      before,
      ...after !== void 0 ? { after } : {},
      ...declaredName !== void 0 ? { declaredName } : {}
    };
  }
  function leverSentence(reading) {
    if (reading.after === void 0) return reading.before;
    const named = reading.declaredName ?? (reading.lever.memberArchetype ? `${reading.lever.term} · ${reading.lever.memberArchetype}` : reading.lever.term);
    return `${reading.before}${named}${reading.after}`;
  }
  function workingRuns(inputs, language) {
    const runs = [];
    for (const input of inputs) {
      const formula = typeof input.formula === "string" ? input.formula : null;
      const read = "memberArchetype" in input ? { term: String(input.term), memberKind: input.memberArchetype ? String(input.memberArchetype) : "" } : { term: String(input.term), value: formatNumberIn(input.value, void 0, language) };
      const current = runs[runs.length - 1];
      if (current && current.formula === formula) current.inputs.push(read);
      else runs.push({ formula, inputs: [read] });
    }
    return runs;
  }

  // vos.Tendril/src/wording/profileReading.ts
  function profilePoints(value) {
    const grid = gridOf(value);
    if (!grid || grid.rows !== 1 && grid.columns !== 1) return null;
    return grid.values.map((value2, at) => ({ distanceMetres: at * grid.cellSizeMetres, value: value2 }));
  }
  function profileSpanOf(from, to) {
    const start = asNumber(from ?? null);
    const end = asNumber(to ?? null);
    return start !== null && end !== null ? { from: start, to: end } : null;
  }
  function profileFigures(points, span) {
    let lowest = Infinity;
    let highest = -Infinity;
    for (const point of points) {
      if (point.value === null) continue;
      if (span && (point.distanceMetres < span.from || point.distanceMetres > span.to)) continue;
      if (point.value < lowest) lowest = point.value;
      if (point.value > highest) highest = point.value;
    }
    return lowest <= highest ? { lowest, highest, difference: highest - lowest } : null;
  }
  function profileWords(figures, format, unit, language) {
    const worded = (value) => formatWithUnitIn(value, format, unit, language);
    return { lowest: worded(figures.lowest), highest: worded(figures.highest), difference: worded(figures.difference) };
  }

  // vos.Tendril/src/i18n/chartWords.ts
  var en2 = {
    monthSpan: "{{first}} to {{last}}",
    kept: "{{percent}}% kept",
    above: "above {{threshold}}",
    below: "below {{threshold}}",
    yes: "Yes",
    no: "No",
    share: "Share",
    notUsed: "Not used",
    laidOver: "{{part}}, laid over the others",
    score: "Score",
    rangeBar: { recordedHigh: "Recorded high", designHigh: "Design high", averageHigh: "Average high", mean: "Mean", averageLow: "Average low", designLow: "Design low", recordedLow: "Recorded low" },
    boxPlot: { whiskerLow: "Line bottom", boxLow: "Box bottom", median: "Median", boxHigh: "Box top", whiskerHigh: "Line top", percentile: "Percentile {{value}}" }
  };
  var CHART_WORDS = {
    en: en2,
    de: {
      monthSpan: "{{first}} bis {{last}}",
      kept: "{{percent}} % verbleiben",
      above: "über {{threshold}}",
      below: "unter {{threshold}}",
      yes: "Ja",
      no: "Nein",
      share: "Anteil",
      notUsed: "Nicht genutzt",
      laidOver: "{{part}}, liegt über den anderen",
      score: "Punktzahl",
      rangeBar: { recordedHigh: "Höchstwert", designHigh: "Auslegungshoch", averageHigh: "Mittleres Hoch", mean: "Mittel", averageLow: "Mittleres Tief", designLow: "Auslegungstief", recordedLow: "Tiefstwert" },
      boxPlot: { whiskerLow: "Linie unten", boxLow: "Box unten", median: "Median", boxHigh: "Box oben", whiskerHigh: "Linie oben", percentile: "Perzentil {{value}}" }
    },
    es: {
      monthSpan: "de {{first}} a {{last}}",
      kept: "{{percent}} % se mantiene",
      above: "por encima de {{threshold}}",
      below: "por debajo de {{threshold}}",
      yes: "Sí",
      no: "No",
      share: "Proporción",
      notUsed: "Sin usar",
      laidOver: "{{part}}, superpuesto a los demás",
      score: "Puntuación",
      rangeBar: { recordedHigh: "Máxima registrada", designHigh: "Máxima de diseño", averageHigh: "Máxima media", mean: "Media", averageLow: "Mínima media", designLow: "Mínima de diseño", recordedLow: "Mínima registrada" },
      boxPlot: { whiskerLow: "Línea abajo", boxLow: "Caja abajo", median: "Mediana", boxHigh: "Caja arriba", whiskerHigh: "Línea arriba", percentile: "Percentil {{value}}" }
    },
    fr: {
      monthSpan: "de {{first}} à {{last}}",
      kept: "{{percent}} % conservés",
      above: "au-dessus de {{threshold}}",
      below: "en dessous de {{threshold}}",
      yes: "Oui",
      no: "Non",
      share: "Part",
      notUsed: "Non utilisé",
      laidOver: "{{part}}, superposé aux autres",
      score: "Score",
      rangeBar: { recordedHigh: "Maximum enregistré", designHigh: "Maximum de conception", averageHigh: "Maximum moyen", mean: "Moyenne", averageLow: "Minimum moyen", designLow: "Minimum de conception", recordedLow: "Minimum enregistré" },
      boxPlot: { whiskerLow: "Bas du trait", boxLow: "Bas de la boîte", median: "Médiane", boxHigh: "Haut de la boîte", whiskerHigh: "Haut du trait", percentile: "Centile {{value}}" }
    },
    it: {
      monthSpan: "da {{first}} a {{last}}",
      kept: "{{percent}}% mantenuto",
      above: "sopra {{threshold}}",
      below: "sotto {{threshold}}",
      yes: "Sì",
      no: "No",
      share: "Quota",
      notUsed: "Non utilizzato",
      laidOver: "{{part}}, sovrapposto agli altri",
      score: "Punteggio",
      rangeBar: { recordedHigh: "Massima registrata", designHigh: "Massima di progetto", averageHigh: "Massima media", mean: "Media", averageLow: "Minima media", designLow: "Minima di progetto", recordedLow: "Minima registrata" },
      boxPlot: { whiskerLow: "Linea in basso", boxLow: "Scatola in basso", median: "Mediana", boxHigh: "Scatola in alto", whiskerHigh: "Linea in alto", percentile: "Percentile {{value}}" }
    },
    nl: {
      monthSpan: "{{first}} tot en met {{last}}",
      kept: "{{percent}}% behouden",
      above: "boven {{threshold}}",
      below: "onder {{threshold}}",
      yes: "Ja",
      no: "Nee",
      share: "Aandeel",
      notUsed: "Niet gebruikt",
      laidOver: "{{part}}, ligt over de andere heen",
      score: "Score",
      rangeBar: { recordedHigh: "Hoogste meting", designHigh: "Ontwerpmaximum", averageHigh: "Gemiddeld maximum", mean: "Gemiddelde", averageLow: "Gemiddeld minimum", designLow: "Ontwerpminimum", recordedLow: "Laagste meting" },
      boxPlot: { whiskerLow: "Lijn onder", boxLow: "Doos onder", median: "Mediaan", boxHigh: "Doos boven", whiskerHigh: "Lijn boven", percentile: "Percentiel {{value}}" }
    },
    ar: {
      monthSpan: "من {{first}} إلى {{last}}",
      kept: "يبقى {{percent}}٪",
      above: "فوق {{threshold}}",
      below: "تحت {{threshold}}",
      yes: "نعم",
      no: "لا",
      share: "الحصة",
      notUsed: "غير مستخدم",
      laidOver: "{{part}}، فوق الاستخدامات الأخرى",
      score: "النتيجة",
      rangeBar: { recordedHigh: "أعلى قيمة مسجّلة", designHigh: "الحد الأعلى التصميمي", averageHigh: "متوسط الحد الأعلى", mean: "المتوسط", averageLow: "متوسط الحد الأدنى", designLow: "الحد الأدنى التصميمي", recordedLow: "أدنى قيمة مسجّلة" },
      boxPlot: { whiskerLow: "أسفل الخط", boxLow: "أسفل الصندوق", median: "الوسيط", boxHigh: "أعلى الصندوق", whiskerHigh: "أعلى الخط", percentile: "المئين {{value}}" }
    }
  };
  function chartWordsIn(language) {
    const byLanguage = CHART_WORDS;
    return byLanguage[language] ?? byLanguage[primarySubtag(language)] ?? en2;
  }
  function filledIn(words, values) {
    return words.replace(/\{\{(\w+)\}\}/g, (place, name) => name in values ? String(values[name]) : place);
  }

  // vos.Tendril/src/wording/chartGroups.ts
  function groupsByKey(result) {
    const groups = /* @__PURE__ */ new Map();
    for (const row of asRows(result)) {
      const value = nullableNumber(row.value);
      if (typeof row.key === "string" && value !== null) groups.set(row.key, value);
    }
    return groups;
  }
  function rowLabel(row, labelKey, wordingKey, language) {
    const words = wordingKey === void 0 ? void 0 : wordingIn(row[wordingKey]) ?? void 0;
    return wordsInLanguage(words, language) ?? String(row[labelKey] ?? "");
  }
  function rowsInStatedOrder(rows, orderKey) {
    const placeOf = (row) => (orderKey === void 0 ? null : nullableNumber(row[orderKey])) ?? Infinity;
    return [...rows].sort((one, other) => placeOf(one) === placeOf(other) ? 0 : placeOf(one) - placeOf(other));
  }
  function answeredRanges(stated, bounds) {
    return (stated ?? []).map((entry, at) => ({
      entry,
      from: entry.from ? asNumber(bounds[at * 2]?.value ?? null) : null,
      to: entry.to ? asNumber(bounds[at * 2 + 1]?.value ?? null) : null
    })).filter(({ entry, from, to }) => (!entry.from || from !== null) && (!entry.to || to !== null)).map(({ entry, from, to }) => ({ label: entry.label, colour: entry.colour, from, to }));
  }
  function classHolding(classes, value) {
    return classes.find((entry) => (entry.from === null || value >= entry.from) && (entry.to === null || value < entry.to));
  }
  function sharesOfClasses(classes, values) {
    const counts = /* @__PURE__ */ new Map();
    let answered = 0;
    for (const value of values) {
      answered += 1;
      const holding = classHolding(classes, value);
      if (holding) counts.set(holding, (counts.get(holding) ?? 0) + 1);
    }
    return classes.map((entry) => ({ ...entry, share: answered === 0 ? 0 : (counts.get(entry) ?? 0) / answered }));
  }

  // vos.Tendril/src/wording/chartShares.ts
  var shareOfHundred = (percent) => percent === null ? null : percent / 100;
  function densityCells(groups) {
    let total = 0;
    for (const count of groups.values()) total += count;
    const cells = [];
    for (const [key, count] of groups) {
      const parts = key.split(",").map(Number);
      if (parts.length !== 2 || parts.some(Number.isNaN)) continue;
      cells.push({ across: parts[0], up: parts[1], share: total > 0 ? count / total : 0 });
    }
    return cells;
  }
  function densityCellWidth(binding, axis) {
    if (binding.kind !== "history") return 1;
    const width = axis === "across" ? binding.bins?.width : binding.pairedWith?.bins.width;
    return width && width > 0 ? width : 1;
  }
  function pieParts(rows, widget, language) {
    return rowsInStatedOrder(rows, widget.orderKey).map((row) => {
      const numberAt = (key) => key === void 0 ? null : nullableNumber(row[key]);
      return {
        id: String(row.id),
        label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
        colour: String(row[widget.colourKey] ?? ""),
        percent: numberAt(widget.shareKey),
        laidOver: (numberAt(widget.laidOverKey) ?? 0) > 0,
        amount: numberAt(widget.amountKey),
        whole: numberAt(widget.wholeKey)
      };
    });
  }
  function pieSlices(parts) {
    let start = 0;
    return parts.flatMap(({ percent, ...part }) => {
      if (part.laidOver || percent === null || percent <= 0) return [];
      const slice = { ...part, percent, start };
      start += percent;
      return [slice];
    });
  }
  function pieNotUsed(parts) {
    const everyShareKnown = parts.every((part) => part.laidOver || part.percent !== null);
    if (!everyShareKnown || parts.length === 0) return 0;
    const drawn = pieSlices(parts).reduce((sum, slice) => sum + slice.percent, 0);
    return Math.max(0, Math.round((100 - drawn) * 10) / 10);
  }
  function shareBoxParts(rows, widget, index, language) {
    return rowsInStatedOrder(rows, widget.orderKey).flatMap((row) => {
      const thing = index.byId.get(String(row.id));
      if (!thing) return [];
      const input = inputOn(thing, widget.property, index);
      return [{
        row,
        input,
        id: thing.Id,
        label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
        percent: nullableNumber(input.inForce),
        amount: widget.amountKey === void 0 ? null : nullableNumber(row[widget.amountKey])
      }];
    });
  }
  function depthLayers(rows, widget, language) {
    return rowsInStatedOrder(rows, widget.orderKey).map((row) => ({
      id: String(row.id),
      label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
      values: widget.parts.map((part) => nullableNumber(row[part.key]))
    })).filter((layer) => layer.values.some((value) => value !== null));
  }
  function roseCellsById(rows, widget, language) {
    const cells = /* @__PURE__ */ new Map();
    for (const row of rows) {
      const bearing = nullableNumber(row[widget.bearingKey]);
      const order = nullableNumber(row[widget.classOrderKey]);
      if (typeof row.id !== "string" || bearing === null || order === null) continue;
      cells.set(row.id.toLowerCase(), {
        bearing,
        speed: {
          order,
          label: rowLabel(row, widget.classLabelKey, widget.classWordingKey, language),
          colour: String(row[widget.classColourKey] ?? "")
        }
      });
    }
    return cells;
  }
  function roseClasses(cells) {
    return [...new Map([...cells.values()].map((cell) => [cell.speed.order, cell.speed])).values()].sort((one, other) => one.order - other.order);
  }
  var drawsARoseAMonth = (counts) => counts?.kind === "history" && counts.steps[0]?.fold === "monthOfYear,value";
  function roseHours(counts, cells, byMonth) {
    const roses = /* @__PURE__ */ new Map();
    for (const [key, hours] of counts) {
      const [month, cellId] = byMonth ? [key.slice(0, key.indexOf(",")), key.slice(key.indexOf(",") + 1)] : ["all", key];
      const cell = cells.get(cellId.toLowerCase());
      if (!cell) continue;
      const rose = roses.get(month) ?? { key: month, total: 0, hours: /* @__PURE__ */ new Map() };
      roses.set(month, rose);
      const sector = rose.hours.get(cell.bearing) ?? /* @__PURE__ */ new Map();
      rose.hours.set(cell.bearing, sector);
      sector.set(cell.speed.order, (sector.get(cell.speed.order) ?? 0) + hours);
      rose.total += hours;
    }
    return [...roses.values()].sort((one, other) => Number(one.key) - Number(other.key));
  }
  var shareInRose = (rose, bearing, order) => (rose.hours.get(bearing)?.get(order) ?? 0) / (rose.total || 1);
  function roseShares(rows, widget, shareKey, language) {
    return rowsInStatedOrder(rows, widget.classOrderKey).map((row) => ({
      id: String(row.id),
      label: rowLabel(row, widget.classLabelKey, widget.classWordingKey, language),
      colour: String(row[widget.classColourKey] ?? ""),
      bearing: nullableNumber(row[widget.bearingKey]),
      percent: nullableNumber(row[shareKey])
    }));
  }
  function countedClasses(counted, rows, byMonth, wholeWindow, language) {
    const groups = rowsInStatedOrder(rows, counted.orderKey).map((row) => ({
      id: typeof row.id === "string" ? row.id.toLowerCase() : "",
      label: rowLabel(row, counted.labelKey, counted.wordingKey, language),
      colour: String(row[counted.colourKey] ?? "")
    })).filter((group) => group.id !== "");
    const declared = new Set(groups.map((group) => group.id));
    const monthTotals = /* @__PURE__ */ new Map();
    const hours = /* @__PURE__ */ new Map();
    for (const [key, count] of byMonth) {
      const month = key.slice(0, key.indexOf(","));
      const group = key.slice(key.indexOf(",") + 1).toLowerCase();
      if (!declared.has(group)) continue;
      monthTotals.set(month, (monthTotals.get(month) ?? 0) + count);
      const ofGroup = hours.get(group) ?? /* @__PURE__ */ new Map();
      hours.set(group, ofGroup.set(month, count));
    }
    const wholeTotal = [...wholeWindow].reduce((sum, [key, count]) => sum + (declared.has(key.toLowerCase()) ? count : 0), 0);
    const wholeOf = (id) => [...wholeWindow].find(([key]) => key.toLowerCase() === id)?.[1];
    return groups.filter((group) => hours.has(group.id)).map((group) => {
      const whole = wholeOf(group.id);
      return {
        label: group.label,
        colour: group.colour,
        groups: new Map([...hours.get(group.id)].map(([month, count]) => [month, count / monthTotals.get(month)])),
        annual: whole === void 0 || wholeTotal === 0 ? void 0 : whole / wholeTotal
      };
    });
  }
  var percentKept = (count, before) => count === null || before === null || before === 0 ? null : Math.round(count / before * 100);
  function normalised(value, metric) {
    const lowIsGood = metric.direction === "down-good";
    const best = metric.best ?? (lowIsGood ? 0 : 100);
    const worst = metric.worst ?? (lowIsGood ? 100 : 0);
    const span = best - worst || 1;
    return Math.max(0, Math.min(1, (value - worst) / span));
  }
  function scoreOf(row, metrics) {
    let total = 0;
    let weights = 0;
    for (const metric of metrics) {
      if (!metric.weight) continue;
      const value = nullableNumber(row[metric.key]);
      if (value === null) return null;
      total += normalised(value, metric) * metric.weight;
      weights += metric.weight;
    }
    return weights ? Math.round(total / weights * 1e3) / 10 : 0;
  }
  function rankedByScore(rows, metrics) {
    const scored = rows.map((row) => ({ row, score: scoreOf(row, metrics) }));
    const placeOf = (score) => score ?? -1;
    return scored.sort((one, other) => placeOf(other.score) - placeOf(one.score));
  }

  // vos.Tendril/src/wording/figuresSentence.ts
  var NAMED_PLACE = /\{(\w+)\}/g;
  function figuresSentence(wording, figures) {
    const named = [...wording.matchAll(NAMED_PLACE)].map(([, name]) => name);
    if (named.some((name) => figures[name] == null)) return null;
    return wording.replace(NAMED_PLACE, (_, name) => figures[name]);
  }

  // vos.Tendril/src/wording/filledCell.ts
  function filledCell(text, row, fill) {
    const value = row[fill.key];
    if (value !== null && value !== void 0 && String(value) !== "") return text.split(fill.words).join(String(value));
    return text.split(` ${fill.words}`).join("").split(fill.words).join("");
  }

  // vos.Tendril/src/wording/listedItems.ts
  function checkListItems(rows, widget, index, language) {
    return rows.filter((row) => widget.groups.includes(String(row[widget.groupKey]))).flatMap((row) => {
      const thing = index.byId.get(String(row.id));
      if (!thing) return [];
      const input = inputOn(thing, widget.property, index);
      const inForce = nullableNumber(row[widget.inForceKey]);
      const available = widget.availableKey === void 0 ? null : nullableNumber(row[widget.availableKey]);
      return [{
        input,
        label: rowLabel(row, widget.labelKey, widget.wordingKey, language),
        group: String(row[widget.groupKey]),
        isIncluded: typeof input.value === "boolean" ? input.value : inForce === null ? null : inForce > 0,
        isAvailable: available !== 0
      }];
    }).sort((one, other) => one.label.localeCompare(other.label, language));
  }
  function checkListGroupName(group, index, language) {
    const thing = index.byId.get(group);
    if (!thing) return group;
    const { name = thing.Name, [PROPERTY_NAME_WORDING]: wording } = effectiveProperties(thing, index);
    return rowLabel({ name, [PROPERTY_NAME_WORDING]: wording }, "name", PROPERTY_NAME_WORDING, language);
  }
  var isShownOn = (row, { shownWhere }) => !shownWhere || row[shownWhere.key] === shownWhere.equals;
  function answersTo(criterion, widget) {
    return asRows(criterion[widget.answersKey] ?? null);
  }
  function statesAnswering(criteria, widget) {
    return [...new Set(criteria.flatMap((criterion) => answersTo(criterion, widget)).map(({ name }) => String(name)))];
  }
  function writtenToItsStep(value, step) {
    if (value === null) return "";
    if (step === void 0) return String(value);
    const places = String(step).split(".")[1]?.length ?? 0;
    return String(Number(value.toFixed(places)));
  }
  function inputName(input, property, language) {
    return wordsInLanguage(input.words, language) ?? property;
  }
  function inputText(input, format, language) {
    if (input.isYesOrNo) {
      const words = chartWordsIn(language);
      return input.value === null ? "—" : input.value === true ? words.yes : words.no;
    }
    const value = nullableNumber(input.value);
    if (value === null || format !== void 0) return formatNumberIn(value, format, language);
    return writtenToItsStep(value, input.step);
  }

  // vos.Tendril/src/wording/drawnFigures.ts
  var BOX_PLOT_PARTS = ["whiskerLow", "boxLow", "median", "boxHigh", "whiskerHigh"];
  var RANGE_BAR_STATISTICS = [
    "recordedHigh",
    "designHigh",
    "averageHigh",
    "mean",
    "averageLow",
    "designLow",
    "recordedLow"
  ];
  var BULLET_FORMAT = "percent";
  function percentileOf(binding) {
    if (binding?.kind !== "history") return null;
    const last = binding.steps.at(-1);
    return last?.function === "Percentile" && typeof last.percentile === "number" ? last.percentile : null;
  }
  var languageOf = (context) => context.language ?? BASE_LANGUAGE;
  async function answerTo(binding, context) {
    if (!binding) return null;
    const answer = context.answers.get(binding) ?? resolveBinding(binding, context);
    context.answers.set(binding, answer);
    return answer;
  }
  async function bindingsRead(bindings, context) {
    const slots = [];
    for (const binding of bindings) slots.push({ kind: binding.kind, result: await answerTo(binding, context) });
    return slots;
  }
  function slotsBeside(widget, read, context) {
    const given = /* @__PURE__ */ new Set([
      ...read,
      ...(widget.figures ?? []).flatMap((figure) => [figure.value, figure.months?.atOrAbove, figure.months?.below]),
      ...(widget.overlayTag ?? []).flatMap((sentence) => sentence.figures.map((figure) => figure.value))
    ]);
    return bindingsRead(slotsOf(widget).filter((binding) => !given.has(binding)), context);
  }
  function rowWithItsWordsFilled(row, columns) {
    const filled = { ...row };
    for (const { key, fill } of columns) {
      if (!fill) continue;
      const { name } = propertyReference(key);
      for (const [reference, text] of Object.entries(row)) {
        if (typeof text === "string" && propertyReference(reference).name === name) filled[reference] = filledCell(text, row, fill);
      }
    }
    return filled;
  }
  async function slotsWithTheRowsFilled(widget, columns, read, context) {
    const slots = await slotsBeside(widget, read, context);
    const rows = await answerTo(widget.rows, context);
    if (!columns.some(({ fill }) => fill)) return slots;
    return slots.map((slot) => slot.result === rows ? { ...slot, result: asRows(rows).map((row) => rowWithItsWordsFilled(row, columns)) } : slot);
  }
  function periodFigures(answer, { scale, format }, language) {
    return asRows(scaledRows(answer, scale)).map((row) => {
      const value = nullableNumber(row.value);
      return { key: String(row.key), value, worded: formatNumberIn(value, format, language) };
    });
  }
  var drawnSeries = ({ label, unit }, figures) => ({ label, ...unit ? { unit } : {}, figures });
  async function periodSeries(parts, context) {
    const language = languageOf(context);
    const series = [];
    for (const part of parts) {
      const figures = periodFigures(await answerTo(part.value, context), part, language);
      const [annual] = groupsByKey(scaledRows(await answerTo(part.annual, context), part.scale)).values();
      if (annual !== void 0) figures.push({ key: "annual", value: annual, worded: formatNumberIn(annual, part.format, language) });
      if (figures.length > 0) series.push(drawnSeries(part, figures));
    }
    return series;
  }
  async function periodChart(widget, parts, context) {
    return {
      series: await periodSeries(parts, context),
      slots: await slotsBeside(widget, parts.flatMap((part) => [part.value, part.annual]), context)
    };
  }
  var readLineSeries = (widget, context) => periodChart(widget, widget.series.map((entry) => ({ ...entry, format: widget.format, unit: widget.unit })), context);
  var readColumns = (widget, context) => periodChart(widget, widget.series.map(({ label, value }) => ({ label, value, format: widget.format, unit: widget.unit })), context);
  var readSmallMultiples = (widget, context) => periodChart(widget, [widget.bars, widget.line], context);
  function readRangeBar(widget, context) {
    const words = chartWordsIn(languageOf(context)).rangeBar;
    return periodChart(widget, RANGE_BAR_STATISTICS.map((statistic) => ({
      label: words[statistic],
      value: widget.months?.[statistic],
      annual: widget.annual?.[statistic],
      format: widget.format,
      unit: widget.unit
    })), context);
  }
  function readBoxPlot(widget, context) {
    const words = chartWordsIn(languageOf(context)).boxPlot;
    return periodChart(widget, BOX_PLOT_PARTS.map((part) => {
      const value = widget.months?.[part];
      const percentile = percentileOf(value);
      return {
        label: percentile === null ? words[part] : filledIn(words.percentile, { value: percentile }),
        value,
        annual: widget.annual?.[part],
        format: widget.format,
        unit: widget.unit
      };
    }), context);
  }
  async function readDivergingBar(widget, context) {
    const language = languageOf(context);
    const words = chartWordsIn(language);
    const parts = [];
    for (const [side, beyond] of [[widget.up, words.above], [widget.down, words.below]]) {
      const threshold = asNumber(await answerTo(side.threshold, context));
      parts.push({
        label: threshold === null ? side.label : `${side.label} · ${filledIn(beyond, { threshold: formatNumberIn(threshold, void 0, language) })}`,
        value: side.value,
        format: widget.format,
        unit: widget.unit
      });
    }
    return {
      series: await periodSeries(parts, context),
      slots: await slotsBeside(widget, [widget.up.value, widget.up.threshold, widget.down.value, widget.down.threshold], context)
    };
  }
  async function readStackedShares(widget, context) {
    const { counted } = widget;
    if (!counted)
      return periodChart(widget, widget.classes.map(({ label, share, annual }) => ({ label, value: share, annual, format: "percent" })), context);
    const language = languageOf(context);
    const classes = countedClasses(
      counted,
      asRows(await answerTo(counted.groups, context)),
      groupsByKey(await answerTo(counted.counts, context)),
      groupsByKey(await answerTo(counted.annual, context)),
      language
    );
    const figure = (key, share) => ({ key, value: share, worded: formatNumberIn(share, "percent", language) });
    return {
      series: classes.map(({ label, groups, annual }) => drawnSeries({ label }, [
        ...[...groups].map(([month, share]) => figure(month, share)),
        ...annual === void 0 ? [] : [figure("annual", annual)]
      ])),
      slots: await slotsBeside(widget, [counted.counts, counted.annual], context)
    };
  }
  async function readHeatmap(widget, context) {
    const language = languageOf(context);
    const answer = await answerTo(widget.value, context);
    const bounds = [];
    for (const bound2 of (widget.classes ?? []).flatMap((entry) => [entry.from, entry.to])) bounds.push({ value: await answerTo(bound2, context) });
    const shares = sharesOfClasses(answeredRanges(widget.classes, bounds), groupsByKey(answer).values()).map(({ label, share }) => ({ key: label, value: share, worded: formatNumberIn(share, "percent", language) }));
    return {
      ...widget.unit ? { unit: widget.unit } : {},
      cells: asRows(answer),
      ...shares.length > 0 ? { series: [drawnSeries({ label: chartWordsIn(language).share }, shares)] } : {},
      slots: await slotsBeside(widget, [widget.value], context)
    };
  }
  async function readDensityGrid(widget, context) {
    const cells = densityCells(groupsByKey(await answerTo(widget.cells, context)));
    if (cells.length === 0) return { slots: await slotsBeside(widget, [], context) };
    return {
      grid: {
        across: { ...widget.across, cellWidth: densityCellWidth(widget.cells, "across") },
        up: { ...widget.up, cellWidth: densityCellWidth(widget.cells, "up") },
        unit: "%",
        cells: cells.map(({ across, up, share }) => ({ across, up, value: Math.round(share * 1e4) / 100 }))
      },
      slots: await slotsBeside(widget, [widget.cells], context)
    };
  }
  function figureOf({ id, label }, value, format, language) {
    return { key: id, label, value, worded: formatNumberIn(value, format, language) };
  }
  async function readPolarShares(widget, context) {
    const language = languageOf(context);
    const rows = asRows(await answerTo(widget.cells, context));
    if (widget.shareKey) {
      const figures = roseShares(rows, widget, widget.shareKey, language).map((share) => figureOf(share, shareOfHundred(share.percent), "percent1", language));
      return { series: [drawnSeries({ label: chartWordsIn(language).share }, figures)], slots: await slotsBeside(widget, [], context) };
    }
    const cells = roseCellsById(rows, widget, language);
    const byMonth = drawsARoseAMonth(widget.counts);
    const roses = roseHours(groupsByKey(await answerTo(widget.counts, context)), cells, byMonth);
    const series = roseClasses(cells).map(({ label, order }) => drawnSeries({ label }, roses.flatMap((rose) => [...rose.hours.keys()].filter((bearing) => rose.hours.get(bearing)?.has(order)).sort((one, other) => one - other).map((bearing) => figureOf({ id: byMonth ? `${rose.key},${bearing}` : String(bearing), label: `${bearing}°` }, shareInRose(rose, bearing, order), "percent", language)))));
    return { series: series.filter(({ figures }) => figures.length > 0), slots: await slotsBeside(widget, [widget.counts], context) };
  }
  async function readPie(widget, context) {
    const language = languageOf(context);
    const words = chartWordsIn(language);
    const parts = pieParts(asRows(await answerTo(widget.rows, context)), widget, language);
    const notUsed = pieNotUsed(parts);
    const shares = parts.map((part) => figureOf(
      { id: part.id, label: part.laidOver ? filledIn(words.laidOver, { part: part.label }) : part.label },
      shareOfHundred(part.percent),
      "percent1",
      language
    ));
    if (notUsed > 0) shares.push(figureOf({ id: "notUsed", label: words.notUsed }, shareOfHundred(notUsed), "percent1", language));
    const measured = (label) => drawnSeries({ label, unit: widget.unit }, parts.map((part) => figureOf(part, part[label], widget.format, language)));
    return {
      series: [drawnSeries({ label: words.share }, shares), ...widget.amountKey ? [measured("amount")] : [], ...widget.wholeKey ? [measured("whole")] : []],
      slots: await slotsBeside(widget, [], context)
    };
  }
  async function readShareBoxes(widget, context) {
    const language = languageOf(context);
    const boxes = shareBoxParts(asRows(await answerTo(widget.rows, context)), widget, context.index, language);
    return {
      series: [
        drawnSeries({ label: chartWordsIn(language).share }, boxes.map((box) => figureOf(box, shareOfHundred(box.percent), "percent1", language))),
        ...widget.amountKey === void 0 ? [] : [drawnSeries({ label: "amount", unit: widget.unit }, boxes.map((box) => figureOf(box, box.amount, widget.format, language)))]
      ],
      slots: await slotsBeside(widget, [], context)
    };
  }
  async function readDepthProfile(widget, context) {
    const language = languageOf(context);
    const layers = depthLayers(asRows(await answerTo(widget.rows, context)), widget, language);
    return {
      series: widget.parts.map((part, at) => drawnSeries(
        { label: part.label, unit: widget.unit },
        layers.map((layer) => figureOf(layer, layer.values[at], widget.format, language))
      )),
      slots: await slotsBeside(widget, [], context)
    };
  }
  async function readBullet(widget, context) {
    const language = languageOf(context);
    const series = [];
    for (const { label, value, format } of widget.rows) {
      const figure = asNumber(await answerTo(value, context));
      series.push(drawnSeries({ label }, [{ key: "value", value: figure, worded: formatNumberIn(figure, format ?? BULLET_FORMAT, language) }]));
    }
    return { series, slots: await slotsBeside(widget, widget.rows.map((row) => row.value), context) };
  }
  async function readFunnel(widget, context) {
    const language = languageOf(context);
    const words = chartWordsIn(language);
    const counts = [];
    const kept = [];
    let before = null;
    for (const [at, { label, count }] of widget.stages.entries()) {
      const value = asNumber(await answerTo(count, context));
      counts.push({ key: label, value, worded: formatNumberIn(value, "integer", language) });
      if (at > 0) {
        const percent = percentKept(value, before);
        kept.push({ key: label, value: shareOfHundred(percent), worded: percent === null ? "—" : filledIn(words.kept, { percent }) });
      }
      before = value;
    }
    return {
      series: [drawnSeries({ label: "count" }, counts), ...kept.length > 0 ? [drawnSeries({ label: "kept" }, kept)] : []],
      slots: await slotsBeside(widget, widget.stages.map((stage) => stage.count), context)
    };
  }
  async function readLeaderboard(widget, context) {
    const language = languageOf(context);
    const ranked = rankedByScore(asRows(await answerTo(widget.entities, context)), widget.metrics).map(({ row, score }) => ({ row, score, id: String(row.id), label: String(row[widget.labelKey ?? "name"] ?? row.name ?? "") }));
    return {
      series: [
        ...widget.metrics.map(({ key, label, format }) => drawnSeries({ label }, ranked.map((entity) => figureOf(entity, nullableNumber(entity.row[key]), format, language)))),
        drawnSeries({ label: chartWordsIn(language).score }, ranked.map((entity) => figureOf(entity, entity.score, "decimal1", language)))
      ],
      slots: await slotsBeside(widget, [], context)
    };
  }
  var isWrittenInItsFormat = (field) => "key" in field && (field.numeric === true || field.render === "agebar");
  async function readListDetail(widget, context) {
    const language = languageOf(context);
    const rows = asRows(await answerTo(widget.rows, context));
    const series = widget.detail.filter(isWrittenInItsFormat).map((field) => drawnSeries(
      { label: field.label ?? field.key, unit: field.unit },
      rows.filter((row) => isShownOn(row, field) && nullableNumber(row[field.key]) !== null).map((row) => figureOf(
        { id: String(row.id), label: rowLabel(row, widget.label.key, widget.label.wordingKey, language) },
        nullableNumber(row[field.key]),
        field.format,
        language
      ))
    ));
    const sentences = [];
    const written = [];
    for (const field of widget.detail) {
      if (!("figures" in field)) continue;
      const words = {};
      for (const [name, binding] of Object.entries(field.figures)) {
        written.push(binding);
        words[name] = answerWords(await answerTo(binding, context), field.format, language);
      }
      const sentence = field.wording && rows.some((row) => isShownOn(row, field)) ? figuresSentence(field.wording, words) : null;
      if (sentence !== null) sentences.push({ ...field.label ? { label: field.label } : {}, sentence });
    }
    const columns = widget.detail.filter((field) => "key" in field);
    return { series, ...sentences.length > 0 ? { sentences } : {}, slots: await slotsWithTheRowsFilled(widget, columns, written, context) };
  }
  async function readInputs(widget, context) {
    const language = languageOf(context);
    const series = [];
    for (const field of widget.fields) {
      const thing = context.index.byId.get(String(await answerTo(thingOfField(field), context)));
      if (!thing) continue;
      if ("predicate" in field) {
        const { chosenId } = choiceOn(thing, field.predicate, context.index);
        const held2 = asRows(await answerTo(field.choicesFrom, context)).find((row) => row.id === chosenId);
        series.push(drawnSeries({ label: field.label }, [{
          key: thing.Id,
          value: held2 ? String(held2.id) : null,
          worded: held2 ? rowLabel(held2, "name", "wording", language) : "—"
        }]));
        continue;
      }
      const input = inputOn(thing, field.property, context.index);
      series.push(drawnSeries({ label: inputName(input, field.property, language), unit: wordsInLanguage(input.unit, language) }, [{
        key: thing.Id,
        value: typeof input.value === "boolean" ? input.value : nullableNumber(input.value),
        worded: inputText(input, field.format, language)
      }]));
    }
    return { series, slots: await slotsBeside(widget, [], context) };
  }
  async function reasonsHeld(thingId, states, format, context) {
    const verdicts = reasonsOn(thingId, states);
    return verdictReadings({ label: "", verdicts, format }, asRows(await answerTo(verdicts, context)), languageOf(context));
  }
  async function readCheckList(widget, context) {
    const language = languageOf(context);
    const drawn = checkListItems(asRows(await answerTo(widget.rows, context)), widget, context.index, language);
    const items = [];
    for (const group of widget.groups) {
      for (const { input, label, isIncluded } of drawn.filter((item) => item.group === group)) {
        const reasons = await reasonsHeld(input.thingId, widget.reasons, widget.format, context);
        items.push({
          key: input.thingId,
          label,
          group: checkListGroupName(group, context.index, language),
          included: isIncluded,
          reasons: reasons.map(({ sentence }) => sentence)
        });
      }
    }
    return { items, slots: await bindingsRead([widget.rows], context) };
  }
  async function readCriteriaList(widget, context) {
    const language = languageOf(context);
    const inOrder = rowsInStatedOrder(asRows(await answerTo(widget.rows, context)), widget.orderKey);
    const judged = await answerTo(widget.judged, context);
    const held2 = judged === null ? [] : await reasonsHeld(String(judged), statesAnswering(inOrder, widget), widget.format, context);
    const reasons = new Map(held2.map(({ state, sentence }) => [state, sentence]));
    return {
      criteria: inOrder.map((criterion) => ({
        key: String(criterion.id),
        label: rowLabel(criterion, widget.labelKey, widget.wordingKey, language),
        answers: answersTo(criterion, widget).flatMap((answer) => {
          const reason = reasons.get(String(answer.name));
          return reason === void 0 ? [] : [{ result: rowLabel(answer, widget.resultKey, widget.resultKey, language), reason }];
        })
      })),
      slots: await slotsBeside(widget, [], context)
    };
  }

  // vos.Tendril/src/wording/gridReading.ts
  function hasTwoRowsAndColumns(grid) {
    return grid.rows >= 2 && grid.columns >= 2;
  }
  function knownRange(values, counted) {
    let lowest = Infinity;
    let highest = -Infinity;
    for (const value of values) {
      if (value === null || !counted(value)) continue;
      if (value < lowest) lowest = value;
      if (value > highest) highest = value;
    }
    return lowest <= highest ? { lowest, highest } : null;
  }
  function gridLegend(grid, widget) {
    if ((widget.classes ?? []).length > 0 || cellsIn(grid) > MOST_CELLS_A_MAP_DRAWS) return null;
    const all = knownRange(grid.values, () => true);
    if (!all) return null;
    const lowest = widget.scale === "logarithmic" ? knownRange(grid.values, (value) => value > 0)?.lowest : all.lowest;
    return { floor: widget.floor ?? lowest ?? 0, ceiling: widget.ceiling ?? all.highest };
  }
  function raisedSurfaceRange(grid) {
    return hasTwoRowsAndColumns(grid) ? knownRange(grid.values, () => true) : null;
  }
  function cellWords(value, format, unit, language) {
    return formatWithUnitIn(value, format, unit, language);
  }
  function cellCountWords(grid, language) {
    return { cells: formatNumberIn(cellsIn(grid), "integer", language), most: formatNumberIn(MOST_CELLS_A_MAP_DRAWS, "integer", language) };
  }

  // vos.Tendril/src/wording/placesMap.ts
  function placesMapReading(widget, answers, language) {
    const { circles = [], places = [], outlines = [], lines = [], plots = [], arrow } = widget;
    const placesFrom = 1 + circles.length;
    const outlinesFrom = placesFrom + places.length;
    const linesFrom = outlinesFrom + outlines.length;
    const plotsFrom = linesFrom + lines.length;
    const plotRows = plots.map((_, at) => asRows(answers[plotsFrom + at]));
    const lastEntryListing = new Map(plotRows.flatMap((rows, at) => rows.map(({ id }) => [id, at])));
    const fromDegrees = arrow ? nullableNumber(answers[plotsFrom + plots.length]) : null;
    return {
      circles: circles.flatMap(({ label, colour, group, latitudeKey, longitudeKey, radiusKey }, at) => asRows(answers[1 + at]).flatMap((row) => {
        const [latitude, longitude, radiusMetres] = [latitudeKey, longitudeKey, radiusKey].map((key) => nullableNumber(row[key]));
        return latitude === null || longitude === null || radiusMetres === null ? [] : [{ label, colour, group, latitude, longitude, radiusMetres }];
      })),
      places: places.flatMap(({ label, colour, group, latitudeKey, longitudeKey, numberKey, filledKey, markedAsEntrances, mobilityHubKey }, at) => asRows(answers[placesFrom + at]).flatMap((row) => {
        const [latitude, longitude] = [latitudeKey, longitudeKey].map((key) => nullableNumber(row[key]));
        if (latitude === null || longitude === null) return [];
        const number2 = numberKey ? nullableNumber(row[numberKey]) : null;
        const hubs = mobilityHubKey ? nullableNumber(row[mobilityHubKey]) : null;
        return [{
          label,
          colour,
          latitude,
          longitude,
          number: number2,
          group: markedAsEntrances ? void 0 : group,
          filled: filledKey === void 0 || Boolean(row[filledKey]),
          ...hubs !== null && { hasMobilityHub: hubs > 0 }
        }];
      }).sort((one, other) => (one.number ?? 0) - (other.number ?? 0))),
      outlines: outlines.flatMap(({ label, colour, group, shapeKey }, at) => asRows(answers[outlinesFrom + at]).flatMap((row) => {
        const shape = geometryHeld(row[shapeKey]);
        return shape?.type === "Polygon" ? areaIn(shape.coordinates).map((area) => ({ label, colour, group, ...area })) : [];
      })),
      lines: lines.flatMap(({ label, colour, group, lineKey, widthKey, widthMetres: statedMetres }, at) => asRows(answers[linesFrom + at]).flatMap((row) => {
        const shape = geometryHeld(row[lineKey]);
        const line = shape?.type === "LineString" ? positionsIn(shape.coordinates) : [];
        const widthMetres = widthKey === void 0 ? statedMetres ?? null : nullableNumber(row[widthKey]);
        return line.length < 2 || widthMetres === null ? [] : [{ label, colour, group, line, widthMetres }];
      })),
      plots: plots.flatMap(({ label, colour, group, latitudeKey, longitudeKey, widthKey, depthKey, bearingKey, colourKey, wordingKey }, at) => plotRows[at].filter(({ id }) => id === void 0 || lastEntryListing.get(id) === at).flatMap((row) => {
        const [latitude, longitude, widthMetres, depthMetres, bearingDegrees] = [latitudeKey, longitudeKey, widthKey, depthKey, bearingKey].map((key) => nullableNumber(row[key]));
        if (latitude === null || longitude === null || widthMetres === null || depthMetres === null || bearingDegrees === null) return [];
        const words = wordingKey === void 0 ? null : wordingIn(row[wordingKey]);
        const colourOfItsKind = colourKey === void 0 ? null : row[colourKey];
        return [{
          label: wordsInLanguage(words ?? void 0, language) ?? label,
          colour: typeof colourOfItsKind === "string" && colourOfItsKind !== "" ? colourOfItsKind : colour,
          group,
          latitude,
          longitude,
          widthMetres,
          depthMetres,
          bearingDegrees
        }];
      })),
      arrow: arrow && fromDegrees !== null ? { label: arrow.label, towardsDegrees: (fromDegrees + 180) % 360 } : null,
      ...widget.zones && { zones: zonesRead(widget.zones, answers.slice(plotsFrom + plots.length + (arrow ? 1 : 0)), language) }
    };
  }
  function zonesRead(zones, [rows, uses, limitsStated], language) {
    const limits = asRows(limitsStated).flatMap((row) => {
      const figure = nullableNumber(row[zones.figureKey]);
      return figure === null ? [] : [{ zone: row[zones.zoneKey], limit: textHeld2(row[zones.limitKey]), figure, source: textHeld2(row[zones.limitSourceKey]) }];
    });
    return {
      drawn: asRows(rows).filter((row) => row[zones.layerKindKey] === zones.layerKind).flatMap((row) => {
        const areas = areasHeld(row[zones.shapeKey]);
        return areas.length === 0 || typeof row.id !== "string" ? [] : [{
          id: row.id,
          name: textHeld2(row.name),
          areas,
          usesNotAllowed: textHeld2(row[zones.usesNotAllowedKey]).split(", ").filter((use2) => use2 !== ""),
          source: textHeld2(row[zones.sourceKey]),
          limits: limits.filter(({ zone }) => zone === row.id).map(({ limit, figure, source }) => ({ limit, figure, source }))
        }];
      }),
      uses: asRows(uses).flatMap((row) => typeof row.id !== "string" ? [] : [{
        id: row.id,
        label: wordsInLanguage(wordingIn(row[zones.wordingKey]) ?? void 0, language) ?? textHeld2(row.name)
      }])
    };
  }
  function textHeld2(held2) {
    return typeof held2 === "string" ? held2 : "";
  }
  function areasHeld(held2) {
    const shape = geometryHeld(held2);
    if (shape?.type === "Polygon") return areaIn(shape.coordinates);
    return shape?.type === "MultiPolygon" && Array.isArray(shape.coordinates) ? shape.coordinates.flatMap(areaIn) : [];
  }
  function areaIn(rings) {
    const [corners = [], ...inner] = Array.isArray(rings) ? rings.map(positionsIn) : [];
    const holes = inner.filter((hole) => hole.length > 0);
    return corners.length === 0 ? [] : [{ corners, ...holes.length > 0 && { holes } }];
  }
  function geometryHeld(held2) {
    if (typeof held2 !== "string") return held2 !== null && typeof held2 === "object" ? held2 : null;
    try {
      const parsed = JSON.parse(held2);
      return parsed !== null && typeof parsed === "object" ? parsed : null;
    } catch {
      return null;
    }
  }
  function positionsIn(coordinates) {
    const isPosition = (point) => Array.isArray(point) && Number.isFinite(point[0]) && Number.isFinite(point[1]);
    return Array.isArray(coordinates) && coordinates.every(isPosition) ? coordinates : [];
  }

  // vos.Tendril/src/wording/monthStripWords.ts
  var NAMED_PLACE2 = /\{(\w+)\}/g;
  function monthsCrossing(drawn, line, side) {
    if (line === null) return null;
    return drawn.flatMap((value, at) => value !== null && (side === "atOrAbove" ? value >= line : value < line) ? [at + 1] : []);
  }
  function monthSpans(months, monthName, language, spanWords) {
    const listed = new Set(months);
    const after = (month) => month % 12 + 1;
    const before = (month) => (month + 10) % 12 + 1;
    const firsts = listed.size === 12 ? [1] : [...listed].filter((month) => !listed.has(before(month))).sort((a, b) => a - b);
    const spans = [];
    for (const first of firsts) {
      let last = first;
      while (listed.has(after(last)) && after(last) !== first) last = after(last);
      const firstWords = monthName(first);
      const lastWords = monthName(last);
      if (firstWords === void 0 || lastWords === void 0) return null;
      spans.push(first === last ? firstWords : spanWords(firstWords, lastWords));
    }
    return new Intl.ListFormat(language, { style: "long", type: "conjunction" }).format(spans);
  }
  function wordedText(text, figures) {
    if (text === void 0) return null;
    const words = Object.fromEntries([...figures].map(([key, figure]) => [key, figure && "words" in figure ? figure.words : null]));
    return figuresSentence(text, words);
  }
  function widgetSentences(says, figures) {
    return (says ?? []).flatMap((sentence) => {
      const namesAnEmptyList = [...sentence.reads.matchAll(NAMED_PLACE2)].some(([, key]) => {
        const figure = figures.get(key);
        return figure !== null && figure !== void 0 && "emptyList" in figure;
      });
      if (namesAnEmptyList) return sentence.whenEmpty === void 0 ? [] : [sentence.whenEmpty];
      const filled = wordedText(sentence.reads, figures);
      return filled === null ? [] : [filled];
    });
  }

  // vos.Tendril/src/wording/widgetWords.ts
  function figureBinding(figure) {
    return figure.value ?? figure.months?.atOrAbove ?? figure.months?.below;
  }
  function widgetWordBindings(widget) {
    const strip = widget.type === "monthStrip" && (widget.figures ?? []).some((figure) => figure.months !== void 0) ? widget : void 0;
    return [strip?.value, strip?.monthWords?.rows, ...(widget.figures ?? []).map(figureBinding)];
  }
  function widgetWords(widget, results, language, spanWords) {
    const [drawnResult, monthWordRows, ...answers] = results;
    const scale = widget.type === "monthStrip" ? widget.scale ?? 1 : 1;
    const drawnByMonth = groupsByKey(drawnResult ?? null);
    const drawn = Array.from({ length: 12 }, (_, at) => {
      const value = drawnByMonth.get(String(at + 1));
      return value === void 0 ? null : value * scale;
    });
    const monthName = monthNamer(widget, monthWordRows ?? null, language);
    const figures = /* @__PURE__ */ new Map();
    for (const [at, figure] of (widget.figures ?? []).entries()) {
      const answer = answers[at] ?? null;
      figures.set(figure.key, figure.months !== void 0 ? monthsFigure(figure, answer, drawn, monthName, language, spanWords) : valueFigure(figure, answer, language));
    }
    return {
      title: wordedText(widget.title, figures),
      hint: wordedText("hint" in widget ? widget.hint : void 0, figures),
      says: widgetSentences(widget.says, figures)
    };
  }
  function valueFigure(figure, answer, language) {
    if (figure.value?.kind === "verdict") {
      const held2 = asRows(answer)[0];
      if (held2 === void 0 || typeof held2.reads !== "string") return null;
      const numberOrNone2 = (stated) => typeof stated === "number" ? stated : null;
      const figures = { value: numberOrNone2(held2.value), target: numberOrNone2(held2.target), named: held2.figures };
      const words = verdictSentence(held2.reads, figures, language, figure.format, figure.unit);
      return words === "" ? null : { words };
    }
    const number2 = asNumber(answer);
    if (number2 === null) return null;
    return { words: formatWithUnitIn(number2, figure.format, figure.unit, language) };
  }
  function monthsFigure(figure, answer, drawn, monthName, language, spanWords) {
    const months = monthsCrossing(drawn, asNumber(answer), figure.months?.atOrAbove !== void 0 ? "atOrAbove" : "below");
    if (months === null) return null;
    if (months.length === 0) return { emptyList: true };
    const words = monthSpans(months, monthName, language, spanWords);
    return words === null ? null : { words };
  }
  function monthNamer(widget, rows, language) {
    if (widget.type !== "monthStrip" || widget.monthWords === void 0) {
      return (month) => dateIn(new Date(Date.UTC(2001, month - 1, 1)), language, { month: "long", timeZone: "UTC" });
    }
    return modelMonthNamer(widget.monthWords, rows, language);
  }
  function modelMonthNamer({ orderKey, wordingKey }, rows, language) {
    const byOrder = new Map(asRows(rows).map((row) => [Number(row[orderKey]), wordsInLanguage(wordingIn(row[wordingKey]) ?? void 0, language)]));
    return (month) => byOrder.get(month);
  }

  // vos.Tendril/src/wording/readWidget.ts
  async function readKpi(widget, context, language) {
    const value = await answerTo(widget.value, context);
    const isAWord = typeof value === "string" && value !== "";
    return {
      value,
      worded: figureText(value, widget.format, language),
      ...widget.unit && !isAWord ? { unit: widget.unit } : {},
      origin: originLines(asRows(await answerTo(widget.origin, context)))
    };
  }
  async function readVerdict(widget, context, language) {
    const rows = [];
    for (const row of widget.rows) {
      const verdicts = verdictReadings(row, asRows(await answerTo(row.verdicts, context)), language);
      rows.push({
        label: row.label,
        verdicts: verdicts.map((verdict) => ({ state: verdict.state, sentence: verdict.sentence, levers: verdict.levers.map(leverSentence) }))
      });
    }
    return { rows };
  }
  async function readWorking(widget, context, language) {
    const rows = [];
    for (const row of widget.rows) {
      const value = asNumber(await answerTo(row.value, context));
      rows.push({
        label: row.label,
        value,
        worded: formatNumberIn(value, row.format, language),
        ...row.unit ? { unit: row.unit } : {},
        runs: workingRuns(asRows(await answerTo(row.working, context)), language)
      });
    }
    return { rows };
  }
  async function periodColumn({ label, value, format, unit, scale }, context, language) {
    return { label, ...unit ? { unit } : {}, periods: periodFigures(await answerTo(value, context), { scale, format }, language) };
  }
  async function readHistoryTable(widget, context, language) {
    const columns = [];
    for (const series of widget.series) columns.push(await periodColumn(series, context, language));
    return { columns };
  }
  async function readMonthStrip(widget, context, language) {
    const { value, low, note, format, unit, scale } = widget;
    const columns = [await periodColumn({ label: "value", value, format, unit, scale }, context, language)];
    if (low) columns.push(await periodColumn({ label: "low", value: low, format, unit, scale }, context, language));
    if (note) columns.push(await periodColumn({ label: "note", ...note }, context, language));
    return { columns, slots: await slotsBeside(widget, [value, low, note?.value], context) };
  }
  async function readProfileLine(widget, context, language) {
    const points = profilePoints(await answerTo(widget.profile, context));
    const span = widget.span ? profileSpanOf(await answerTo(widget.span.from, context), await answerTo(widget.span.to, context)) : null;
    const figures = points ? profileFigures(points, span) : null;
    return { span, figures, worded: figures ? profileWords(figures, widget.format, widget.unit, language) : null };
  }
  async function readGridMap(widget, context, language) {
    const slots = await slotsBeside(widget, [], context);
    const grid = gridOf(slots[0]?.result);
    const legend = grid ? gridLegend(grid, widget) : null;
    const worded = (value) => cellWords(value, widget.format, widget.unit, language);
    return {
      slots,
      cells: grid ? cellsIn(grid) : null,
      drawn: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
      legend,
      worded: grid ? { ...cellCountWords(grid, language), legend: legend ? { floor: worded(legend.floor), ceiling: worded(legend.ceiling) } : null } : null
    };
  }
  async function readPlacesMap(widget, context, language) {
    const slots = await slotsBeside(widget, [], context);
    return { slots, ...placesMapReading(widget, slots.map((slot) => slot.result), language) };
  }
  async function readRaisedSurface(widget, context, language) {
    const slots = await slotsBeside(widget, [], context);
    const grid = gridOf(slots[0]?.result);
    const range = grid ? raisedSurfaceRange(grid) : null;
    const worded = (value) => cellWords(value, widget.format, widget.unit, language);
    return {
      slots,
      cells: grid ? cellsIn(grid) : null,
      tabled: grid !== null && cellsIn(grid) <= MOST_CELLS_A_MAP_DRAWS,
      range,
      worded: grid ? { ...cellCountWords(grid, language), range: range ? { lowest: worded(range.lowest), highest: worded(range.highest) } : null } : null
    };
  }
  async function readTable(widget, context) {
    return { ...widget.columns ? { columns: widget.columns } : {}, slots: await slotsWithTheRowsFilled(widget, widget.columns ?? [], [], context) };
  }
  async function readAsAnswered(widget, context) {
    return { slots: await slotsBeside(widget, [], context) };
  }
  var READINGS = {
    kpi: readKpi,
    funnel: readFunnel,
    bullet: readBullet,
    table: readTable,
    listDetail: readListDetail,
    gantt: readAsAnswered,
    leaderboard: readLeaderboard,
    verdict: readVerdict,
    working: readWorking,
    exceptionBar: readAsAnswered,
    rangeBar: readRangeBar,
    boxPlot: readBoxPlot,
    depthProfile: readDepthProfile,
    polarShares: readPolarShares,
    pie: readPie,
    inputs: readInputs,
    shareBoxes: readShareBoxes,
    checkList: readCheckList,
    criteriaList: readCriteriaList,
    densityGrid: readDensityGrid,
    gridMap: readGridMap,
    placesMap: readPlacesMap,
    profileLine: readProfileLine,
    raisedSurface: readRaisedSurface,
    lineSeries: readLineSeries,
    columns: readColumns,
    historyTable: readHistoryTable,
    monthStrip: readMonthStrip,
    overlayMap: readAsAnswered,
    heatmap: readHeatmap,
    stackedShares: readStackedShares,
    divergingBar: readDivergingBar,
    smallMultiples: readSmallMultiples,
    action: readAsAnswered,
    form: readAsAnswered
  };
  async function titleAndSentences(widget, context, language) {
    if (widget.figures === void 0 && widget.says === void 0) return widget.title !== void 0 ? { title: widget.title } : {};
    const answers = [];
    for (const binding of widgetWordBindings(widget)) answers.push(await answerTo(binding, context));
    const { title, says } = widgetWords(widget, answers, language, (first, last) => filledIn(chartWordsIn(language).monthSpan, { first, last }));
    return { ...title !== null ? { title } : {}, ...says.length > 0 ? { says } : {} };
  }
  async function tagRead(widget, context) {
    if (!widget.overlayTag) return {};
    const tag = [];
    for (const { wordingKey, figures } of widget.overlayTag)
      tag.push({ reads: wordingKey, series: await periodSeries(figures.map(({ key, ...figure }) => ({ label: key, ...figure })), context) });
    return { tag };
  }
  async function readWidget(widget, pageContext) {
    const { type } = widget;
    const language = pageContext.language ?? BASE_LANGUAGE;
    const missingParts = missingPartsOf(widget);
    if (missingParts.length > 0) return { ...widget.title !== void 0 ? { title: widget.title } : {}, type, slots: [], missingParts };
    const context = { ...pageContext, answers: /* @__PURE__ */ new Map() };
    const readings = READINGS;
    const read = readings[type] ?? readAsAnswered;
    return {
      ...await titleAndSentences(widget, context, language),
      ...await tagRead(widget, context),
      type,
      ...await read(widget, context, language)
    };
  }

  // vos.Pages/bundle/readerHost.ts
  void instance.init({
    lng: BASE_LANGUAGE,
    initAsync: false,
    resources: Object.fromEntries(Object.entries(TENDRIL_WORDS).map(([language, words]) => [language, { [TENDRIL_NAMESPACE]: words }]))
  });
  var held = /* @__PURE__ */ new Map();
  var toldOfAWarning;
  function indexHeldAs(key) {
    const index = held.get(key);
    if (!index) throw new Error(`No Things are held as "${key}".`);
    return index;
  }
  function pageOf(index, pageId) {
    const page = discoverDashboardsFromIndex(index).find((candidate) => candidate.id === pageId);
    if (!page) throw new Error(`The Things held include no page with the identifier ${pageId}.`);
    return page;
  }
  function thingOf(index, thingId) {
    const thing = index.byId.get(thingId);
    if (!thing) throw new Error(`The model holds no Thing with the identifier ${thingId}.`);
    return thing;
  }
  var rangesPath = (thingId) => `/api/things/${thingId}/ranges`;
  function readsAnsweredBy(host) {
    const got = async (path) => JSON.parse(await host.get(path));
    const posted = async (path, body) => JSON.parse(await host.post(path, JSON.stringify(body ?? {})));
    return {
      thingsInState: (state, narrowing) => got(thingsInStatePath(state, narrowing)),
      // A Thing whose ranges cannot be read still reads: a verdict it holds is shown without its target.
      thingRanges: (thingId) => got(rangesPath(thingId)).catch(() => null),
      aggregate: (query) => posted("/api/temporal/aggregate", query),
      reduce: (query) => posted("/api/temporal/reduce", query),
      changesSincePromotion: (request) => posted("/api/model/promote/changes", request),
      fromService: (endpoint, body) => posted(endpoint, body)
    };
  }
  function contextFor(index, scopeId, language, host, compareArchetype) {
    return { index, scopeId, compareArchetype, reads: readsAnsweredBy(host), language, warn: toldOfAWarning };
  }
  function writesAnsweredBy(writes) {
    const notARead = () => {
      throw new Error("Sending a press reads nothing.");
    };
    return {
      thingsInState: notARead,
      thingRanges: notARead,
      aggregate: notARead,
      reduce: notARead,
      fromService: notARead,
      press: async (path, body) => JSON.parse(await writes.press(path, JSON.stringify(body))),
      recordAction: (description, succeeded) => writes.recordAction(description, succeeded),
      relate: (subjectId, predicateId, targetId) => writes.relate(subjectId, predicateId, targetId),
      stampTime: (thingId, property, at) => writes.stamp(thingId, property, at.toISOString())
    };
  }
  var quoted = (value) => JSON.stringify(value);
  var messageOf = (refused) => refused instanceof Error ? refused.message : String(refused);
  var isAnActionList = (widget) => widget.type === "action";
  var isPressed = (widget) => widget.type === "action" || widget.type === "form";
  function widgetsOf(page) {
    return page.specification.sections.flatMap((section) => section.widgets);
  }
  function pressedWidgetsWritten(page) {
    const sections = page.specification?.sections ?? [];
    return sections.flatMap((section) => Array.isArray(section?.widgets) ? section.widgets : []).filter((widget) => Boolean(widget) && isPressed(widget));
  }
  var isWritten2 = (text) => typeof text === "string" && text.trim() !== "";
  var textOr = (text, otherwise) => isWritten2(text) ? text : otherwise;
  var textsOf = (texts) => [...new Set(texts.filter(isWritten2))];
  function oneTitled(page, title, isOne, called, notOne) {
    const titled = widgetsOf(page).filter((widget) => widget.title === title);
    const found = titled.filter(isOne);
    if (found.length === 1) return found[0];
    if (found.length > 1) throw new Error(`More than one ${called} on the page "${page.name}" has the title ${quoted(title)}`);
    if (titled.length > 0) throw new Error(`${notOne}: ${quoted(title)}`);
    throw new Error(`No widget on the page "${page.name}" has the title ${quoted(title)}`);
  }
  var actionWidgetOf = (page, title) => oneTitled(page, title, isAnActionList, "action widget", "Only an action widget offers choices, and this widget is not one");
  var pressedWidgetOf = (page, title) => oneTitled(page, title, isPressed, "action list or form", "Only an action list or a form is pressed, and this widget is neither");
  function rowsMatching(widget, rows, asked) {
    const byId = rows.filter((row) => String(row.id ?? "").toLowerCase() === asked.toLowerCase());
    return byId.length === 1 ? byId : rows.filter((row) => {
      const name = nameOf(widget, row);
      return name === asked || Object.values(wordingIn(name) ?? {}).includes(asked);
    });
  }
  var readsOneRow = (binding) => binding.kind === "stateList" && binding.limit === void 0;
  async function rowsOf(binding, context, thingId) {
    return asRows(await (thingId !== void 0 && readsOneRow(binding) ? resolveStateList(binding, context, thingId) : resolveBinding(binding, context)));
  }
  async function rowOf(widget, rows, asked, context, thingId) {
    const matching = rowsMatching(widget, rows, asked);
    if (matching.length === 1) return matching[0];
    if (matching.length > 1) {
      throw new Error(`More than one row of this widget is named so. Ask by identifier, one of ${matching.map((row) => quoted(String(row.id ?? ""))).join(", ")}: ${quoted(asked)}`);
    }
    if (widget.decided) {
      const decided = rowsMatching(widget, await rowsOf(widget.decided.rows, context, thingId), asked);
      if (decided.length === 1) {
        throw new Error(`The row ${quoted(rowNamed(widget, decided[0], context.language ?? BASE_LANGUAGE).name)} was already decided: ${quoted(String(decided[0][widget.decided.decision] ?? ""))}. It was asked as: ${quoted(asked)}`);
      }
    }
    throw new Error(`The widget lists no row with this identifier or name: ${quoted(asked)}`);
  }
  var SECRET_REFUSED = "It asks a secret, which is not sent through this program. Press it on the page.";
  var CHANGE_REFUSED = "It changes the model itself, which is not done through this program. Press it on the page.";
  function pressRefusedFor(fields, changesTheModel) {
    if (changesTheModel) return CHANGE_REFUSED;
    return fields.some((field) => field.kind === "secret") ? SECRET_REFUSED : void 0;
  }
  function pageInHand(key, pageId, scopeId, language, host) {
    const index = indexHeldAs(key);
    const page = pageOf(index, pageId);
    if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
    return { page, context: contextFor(index, scopeId, language, host, page.specification.compare?.archetype) };
  }
  async function actionListInHand(widget, context, language, thingId) {
    const rows = await rowsOf(widget.rows, context, thingId);
    const drawn = widget.writes.choicesFrom ? asRows(await resolveBinding(widget.writes.choicesFrom.from, context)) : [];
    return {
      widget,
      rows,
      drawn,
      context,
      offered: offeredChoices(widget, drawn, (thing) => choiceLabelOf(thing, language)),
      states: statesOfferedIn(widget, drawn, context.index)
    };
  }
  async function rowInHand(page, widgetTitle, asked, context, language) {
    const widget = actionWidgetOf(page, widgetTitle);
    const thingId = hasTheShapeOfAnIdentifier(asked) && readsOneRow(widget.rows) ? asked : void 0;
    const inHand = await actionListInHand(widget, context, language, thingId);
    const row = await rowOf(widget, inHand.rows, asked, context, thingId);
    const { id: rowId } = rowNamed(widget, row, language);
    const members = await Promise.all(inHand.states.map((offeredIn) => rowsOf(offeredIn.members, context, rowId)));
    return { ...inHand, row, offered: inHand.offered.filter((offered) => isOfferedOn(rowId, offered, inHand.states, members)) };
  }
  function rostersOfFields(fields, context) {
    return Promise.all(fields.map(async (field) => chooses(field) && field.options ? asRows(await resolveBinding(field.options, context)) : []));
  }
  async function rostersOf(inHand, choice) {
    const fields = asksOf(inHand.widget, choice.choice);
    return choice.choice.asks ? rostersForRow(fields, inHand.context, String(inHand.row.id ?? "")) : rostersOfFields(fields, inHand.context);
  }
  function rowNamed(widget, row, language) {
    return { id: String(row.id ?? ""), name: shownText(nameOf(widget, row), language) };
  }
  async function rowsWithTheirChanges(widget, rows, context) {
    const named = rows.map((row) => rowNamed(widget, row, context.language ?? BASE_LANGUAGE));
    if (!widget.changesSincePromotion) return { rows: named };
    try {
      const followed = asRows(await resolveBinding(widget.changesSincePromotion.follows, context)).map((predicate) => String(predicate.id));
      const changes = await changesSincePromotion(named.map((row) => row.id), followed, context.reads);
      return { rows: named.map((row) => ({ ...row, sinceTheLastPromotion: changes.get(row.id) })) };
    } catch (refused) {
      return { rows: named, changesNotRead: messageOf(refused) };
    }
  }
  function choiceKeyed(inHand, choiceKey) {
    const offered = inHand.offered.find((candidate) => candidate.key === choiceKey);
    if (!offered) throw new Error(`The row is offered no choice with this key: ${quoted(choiceKey)}`);
    return offered;
  }
  function thingStoodFor(inHand, offered) {
    const drawn = inHand.drawn.find((thing) => String(thing.id ?? "") === offered.drawnId);
    return drawn ? { id: String(drawn.id), name: String(drawn.name ?? "") } : void 0;
  }
  function standsFor(inHand, offered) {
    const thing = thingStoodFor(inHand, offered);
    return thing ? { standsFor: thing } : {};
  }
  function writesOfChoice(inHand, offered) {
    if (offered.choice.changes) return [{ write: "change" }];
    const route = routeFor(inHand.widget, offered);
    const predicate = inHand.widget.writes.choicesFrom?.predicate ?? "";
    const first = route ? { write: "post", via: route } : { write: "relate", predicate: relationshipTypeOf(predicate, inHand.context.index)?.name ?? predicate, to: thingStoodFor(inHand, offered) };
    const stamped = stampOf(inHand.widget, offered);
    return [first, ...stamped ? [{ write: "stamp", property: stamped }] : []];
  }
  function offeredOnlyIn(inHand, offered) {
    const states = inHand.states.filter((offeredIn) => offeredIn.drawnId === offered.drawnId).map((offeredIn) => offeredIn.state);
    return states.length > 0 ? { offeredOnlyIn: states } : {};
  }
  function asksListed(fields, rosters) {
    return fields.map((field, position) => ({
      key: field.key,
      label: field.label,
      kind: field.kind ?? "text",
      optional: field.optional === true,
      ...chooses(field) ? rosters ? { from: rosters[position] } : { fromReadForARow: true } : {}
    }));
  }
  var pressableUnless = (refused) => ({ pressable: !refused, ...refused ? { notPressable: refused } : {} });
  async function choicesListed(inHand, row) {
    const choices = [];
    let widgetRosters;
    for (const offered of inHand.offered) {
      const fields = asksOf(inHand.widget, offered.choice);
      const refused = pressRefusedFor(fields, offered.choice.changes !== void 0);
      const rosters = refused ? fields.map(() => []) : !offered.choice.asks ? await (widgetRosters ??= rostersOfFields(fields, inHand.context)) : row ? await rostersForRow(fields, inHand.context, String(row.id ?? "")) : void 0;
      choices.push({
        key: offered.key,
        label: offered.choice.label,
        ...standsFor(inHand, offered),
        ...offeredOnlyIn(inHand, offered),
        asks: asksListed(fields, rosters),
        writes: writesOfChoice(inHand, offered),
        ...pressableUnless(refused)
      });
    }
    return choices;
  }
  async function formListed(widget, context) {
    const { writes } = widget;
    const refused = pressRefusedFor(widget.fields, writes.adds !== void 0);
    const rosters = refused ? widget.fields.map(() => []) : await rostersOfFields(widget.fields, context);
    return {
      widget: widget.title,
      label: widget.submit,
      asks: asksListed(widget.fields, rosters),
      writes: [writes.adds ? { write: "change" } : { write: "post", via: writes.via }],
      ...widget.preview && !refused ? { check: widget.preview.label } : {},
      ...pressableUnless(refused)
    };
  }
  async function formFilled(form, widgetTitle, answersJson, context) {
    const { writes } = form;
    const refused = pressRefusedFor(form.fields, writes.adds !== void 0);
    if (refused || writes.adds) throw new Error(`${refused} The form: ${quoted(widgetTitle)}`);
    return { entered: enteredFrom(answersJson, form.fields, await rostersOfFields(form.fields, context), "form"), post: writes };
  }
  var unreadable = (widget, refused) => ({ widget: widget.title, unreadable: messageOf(refused) });
  function enteredFrom(answersJson, fields, rosters, asking) {
    const answers = JSON.parse(answersJson);
    const entered = {};
    for (const [answeredKey, value] of Object.entries(answers)) {
      const position = fields.findIndex((field) => field.key === answeredKey);
      if (position < 0) throw new Error(`The ${asking} does not ask for this: ${quoted(answeredKey)}`);
      const values = Array.isArray(value) ? value.map(String) : value === null || value === void 0 ? [] : [String(value)];
      if (chooses(fields[position])) {
        const offeredNames = new Set(rosters[position].map((thing) => String(thing.name ?? "")));
        const notOffered = values.find((name) => name.trim() !== "" && !offeredNames.has(name));
        if (notOffered !== void 0) throw new Error(`The field ${quoted(answeredKey)} does not offer this: ${quoted(notOffered)}`);
      }
      entered[answeredKey] = Array.isArray(value) ? values : values[0] ?? "";
    }
    const missing = fields.filter((field) => !complete([field], entered)).map((field) => quoted(field.key));
    if (missing.length > 0) throw new Error(`The ${asking} needs an answer for each of these: ${missing.join(", ")}`);
    return entered;
  }
  function everyRangeOf(ranges) {
    if (!ranges) return [];
    const inherited = (sets) => sets.flatMap((set) => [...set.Ranges, ...inherited(set.Inherited)]);
    const byName = /* @__PURE__ */ new Map();
    for (const range of [...ranges.OwnRanges, ...inherited(ranges.InheritedRanges)]) {
      if (!byName.has(range.Name)) byName.set(range.Name, findRange(range.Name, ranges) ?? range);
    }
    return [...byName.values()];
  }
  function judgementsOf(thing, figure, ranges) {
    const holds = new Set(thing.States ?? []);
    return everyRangeOf(ranges).map((range) => ({ range, compared: range.Comparisons?.[0] })).filter(({ compared }) => compared?.PropertyName === figure).map(({ range, compared }) => ({
      state: range.Name,
      comparison: compared.Operator,
      target: nullableNumber(compared.Value),
      held: holds.has(range.Name)
    }));
  }
  function directionToLeave(comparison, figureMoves) {
    const figureMustRise = comparison === "<" || comparison === "<=" ? true : comparison === ">" || comparison === ">=" ? false : null;
    if (figureMustRise === null) return null;
    return figureMoves === "with" === figureMustRise ? "raise" : "lower";
  }
  function holdingOf(thing, property, index) {
    const own = thing.Properties?.[property] != null;
    const stated = statedProperties(thing)[property] != null;
    const withoutItsOwn = { ...thing, Properties: {}, InheritedOverrides: void 0 };
    const inherited = effectiveProperties(withoutItsOwn, index)[property];
    const from = valueOrigin(withoutItsOwn, property, index).assumedFrom;
    return {
      held: own ? "own" : stated ? "statedOverInherited" : inherited != null ? "inheritedOnly" : "notHeld",
      value: effectiveProperties(thing, index)[property] ?? null,
      ...inherited != null ? { inheritedValue: inherited, inheritedFrom: from } : {},
      origin: valueOrigin(thing, property, index).origin,
      derived: effectiveDerivedDefinitions(thing, index)[property] !== void 0
    };
  }
  async function inputsRead(index, thing, figure, language, ranges) {
    const found = inputsOf(thing, index, figure ?? void 0);
    return {
      thing: { id: thing.Id, name: thing.Name },
      inputs: found.inputs.map((input) => ({
        figure: input.figure,
        term: input.term,
        ...input.words ? { name: input.words[language] ?? input.words[language.split("-")[0]] ?? input.words[BASE_LANGUAGE] ?? null } : {},
        figureMoves: input.figureMoves,
        ...input.memberKind !== void 0 ? { heldByEachMemberOfKind: input.memberKind } : { heldBy: input.heldBy, ...holdingOf(thing, input.term, index) },
        toLeave: judgementsOf(thing, input.figure, ranges).filter((judged) => judged.held).map((judged) => ({ state: judged.state, direction: directionToLeave(judged.comparison, input.figureMoves) })).filter((leaving) => leaving.direction !== null)
      })),
      leftOut: found.leftOut
    };
  }
  var BOUND_NAMES = ["lowest", "highest", "stepSize"];
  function boundsDeclaredIn(index) {
    const declared = /* @__PURE__ */ new Map();
    const namesPropertyOf = index.predicateNameToId.get(NAMES_PROPERTY_OF_PREDICATE);
    if (!namesPropertyOf) return declared;
    const kindsNamedFor = /* @__PURE__ */ new Map();
    for (const relationship of index.relationshipsByPredicate.get(namesPropertyOf) ?? []) {
      kindsNamedFor.set(relationship.SubjectId, [...kindsNamedFor.get(relationship.SubjectId) ?? [], relationship.TargetId]);
    }
    for (const name of thingsOfArchetypeBoundBy(PROPERTY_NAME_ROLE, index)) {
      const properties = effectiveProperties(name, index);
      const property = properties[NAMED_PROPERTY];
      if (typeof property !== "string") continue;
      const bounds = {};
      for (const bound2 of BOUND_NAMES) {
        const stated = nullableNumber(properties[bound2]);
        if (stated !== null) bounds[bound2] = stated;
      }
      if (Object.keys(bounds).length === 0) continue;
      const byKind = declared.get(property) ?? /* @__PURE__ */ new Map();
      for (const kindId of kindsNamedFor.get(name.Id) ?? []) byKind.set(kindId, bounds);
      declared.set(property, byKind);
    }
    return declared;
  }
  function boundsOfTheNearestKind(boundsByKind, holderIds, index) {
    if (!boundsByKind) return null;
    const seen = /* @__PURE__ */ new Set();
    let level = holderIds;
    while (level.length) {
      for (const id of level) {
        const bounds = boundsByKind.get(id);
        if (bounds) return bounds;
      }
      const above = [];
      for (const id of level) {
        seen.add(id);
        for (const parentId of index.isParents.get(id) ?? []) if (!seen.has(parentId)) above.push(parentId);
      }
      level = above;
    }
    return null;
  }
  function carriesTheName(thing, property, index, seen = /* @__PURE__ */ new Set()) {
    if (seen.has(thing.Id)) return false;
    seen.add(thing.Id);
    if (Object.hasOwn(thing.Properties ?? {}, property) || Object.hasOwn(statedProperties(thing), property)) return true;
    return (index.isParents.get(thing.Id) ?? []).some((parentId) => {
      const parent = index.byId.get(parentId);
      return parent !== void 0 && carriesTheName(parent, property, index, seen);
    });
  }
  function statingOf(thing, property, index, declared) {
    const because = effectiveDerivedDefinitions(thing, index)[property] !== void 0 ? "derived" : resolvedWriteKind(thing, property, index) === "ObservationOnly" ? "observationsOnly" : !carriesTheName(thing, property, index) ? "notCarried" : null;
    const bounds = boundsOfTheNearestKind(declared.get(property), [thing.Id], index);
    return {
      canBeStated: because === null,
      ...because !== null ? { cannotBeStatedBecause: because } : {},
      ...bounds ? { bounds } : {}
    };
  }
  function statesHeldBy(thing) {
    return thing.States ?? [];
  }
  async function inputsListed(index, thing, figure, language, ranges) {
    const read = await inputsRead(index, thing, figure, language, ranges);
    const derivedFigures = Object.keys(effectiveDerivedDefinitions(thing, index));
    const values = effectiveProperties(thing, index);
    const declared = boundsDeclaredIn(index);
    const inputs = read.inputs.map((input) => {
      const memberKind = input.heldByEachMemberOfKind;
      const holder = memberKind === void 0 ? thing : kindNamed(memberKind, index);
      return { ...input, ...holder ? statingOf(holder, input.term, index, declared) : { canBeStated: false, cannotBeStatedBecause: "notCarried" } };
    });
    return {
      thing: read.thing,
      derivedFigures,
      inputs,
      leftOut: read.leftOut,
      unknownFigures: (figure === null ? derivedFigures : [figure]).filter((one) => values[one] == null).map((one) => ({
        figure: one,
        absent: absentInputsOf(thing, index, one)
      }))
    };
  }
  function propertiesTwoKindsDeclare(widget, read, index, scopeId) {
    const found = /* @__PURE__ */ new Map();
    const check = (thingId, property) => {
      const thing = thingId ? index.byId.get(thingId) : void 0;
      if (!thing || propertyReference(property).source !== void 0) return;
      const paths = pathsOfName(thing, property, index);
      if (paths.length < 2) return;
      found.set(`${thing.Id} ${property}`, {
        property,
        thing: { id: thing.Id, name: thing.Name },
        paths: paths.map((path) => {
          const declaringKind = propertyReference(path).source;
          return { path, declaredBy: index.byId.get(declaringKind)?.Name ?? declaringKind };
        })
      });
    };
    const thingReached = (reference) => reference === void 0 || reference === SCOPE_REFERENCE ? scopeId : reference;
    for (const binding of bindingsOf(widget)) {
      if (binding.kind === "property") check(thingReached(binding.thing), binding.property);
      else if ((binding.kind === "value" || binding.kind === "origin") && !binding.via) check(thingReached(binding.thing), binding.property);
    }
    if (widget.type === "table") {
      const computed = new Set(widget.rows && "computed" in widget.rows ? (widget.rows.computed ?? []).map((column) => column.key) : []);
      const columns = (widget.columns ?? []).map((column) => column.key).filter((key) => !computed.has(key));
      for (const slot of read.slots ?? []) {
        for (const row of asRows(slot.result)) {
          for (const column of columns) check(typeof row.id === "string" ? row.id : void 0, column);
        }
      }
    }
    return [...found.values()];
  }
  async function sectionsRead(index, page, scopeId, language, host) {
    if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
    const context = contextFor(index, scopeId, language, host, page.specification.compare?.archetype);
    const sections = [];
    for (const section of page.specification.sections) {
      const widgets = [];
      for (const widget of section.widgets) {
        try {
          const read = await readWidget(widget, context);
          const twoKindsDeclare = propertiesTwoKindsDeclare(widget, read, index, scopeId);
          widgets.push(twoKindsDeclare.length > 0 ? { ...read, propertiesTwoKindsDeclare: twoKindsDeclare } : read);
        } catch (refused) {
          widgets.push({ type: widget.type, ...widget.title !== void 0 ? { title: widget.title } : {}, unreadable: messageOf(refused) });
        }
      }
      sections.push({ ...section.title !== void 0 ? { title: section.title } : {}, widgets });
    }
    return sections;
  }
  function tellOfLookups(map, told) {
    const get2 = map.get.bind(map);
    map.get = (key) => {
      const found = get2(key);
      if (found !== void 0) told(key, found);
      return found;
    };
    map.has = (key) => map.get(key) !== void 0;
  }
  function noteLookups(index) {
    const noted = /* @__PURE__ */ new Set();
    const reachedAndNotHeld = /* @__PURE__ */ new Set();
    const isHeld = index.byId.has.bind(index.byId);
    const note = (id) => {
      noted.add(id);
    };
    const noteThing = (_name, thing) => note(thing.Id);
    const noteReached = (id) => {
      (isHeld(id) ? noted : reachedAndNotHeld).add(id);
    };
    index.archetypeMembers.clear();
    index.adjacencyByPredicate.clear();
    index.propertyNames = null;
    tellOfLookups(index.byId, note);
    tellOfLookups(index.byName, noteThing);
    tellOfLookups(index.kindsByName, noteThing);
    tellOfLookups(index.otherTypesByName, (_name, ids) => ids.forEach(note));
    tellOfLookups(index.predicateNameToId, (_name, id) => note(id));
    tellOfLookups(index.predicateIdToName, note);
    const remember = index.adjacencyByPredicate.set.bind(index.adjacencyByPredicate);
    index.adjacencyByPredicate.set = (key, reachedFrom) => {
      tellOfLookups(reachedFrom, (from, reached) => {
        note(from);
        reached.forEach(noteReached);
      });
      return remember(key, reachedFrom);
    };
    return { noted, reachedAndNotHeld };
  }
  var AN_IDENTIFIER = /[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}/gi;
  function noteIdentifiersAnswered(host) {
    const answered = /* @__PURE__ */ new Set();
    const noteIn = (answer) => {
      for (const [identifier] of answer.matchAll(AN_IDENTIFIER)) answered.add(identifier);
      return answer;
    };
    return {
      listening: {
        get: async (path) => noteIn(await host.get(path)),
        post: async (path, bodyJson) => noteIn(await host.post(path, bodyJson))
      },
      answered
    };
  }
  function lookUpInputsOf(widget, thing, index) {
    switch (widget.type) {
      case "table":
        for (const column of widget.columns ?? []) if (column.editable) inputBehind(thing, column.key, index);
        break;
      case "shareBoxes":
      case "checkList":
        inputOn(thing, widget.property, index);
        break;
      case "inputs":
        for (const field of widget.fields) {
          if ("predicate" in field) choiceOn(thing, field.predicate, index);
          else inputOn(thing, field.property, index);
        }
    }
  }
  async function lookUpWhatIsDrawn(widget, context) {
    if (!isShownOnlyInTheConsole(widget.type)) await readWidget(widget, context).catch(() => null);
    for (const binding of slotsDrawnInAChat(widget)) {
      const result = await resolveBinding(binding, context).catch(() => null);
      const cells = typeof result === "string" ? [result] : asRows(result).flatMap((row) => Object.values(row));
      for (const cell of cells) {
        const thing = typeof cell === "string" ? context.index.byId.get(cell) : void 0;
        if (thing) lookUpInputsOf(widget, thing, context.index);
      }
    }
    if (widget.type === "listDetail" && missingPartsOf(widget).length === 0) await lookUpTheDetailsOfEachRow(widget, context);
  }
  async function lookUpTheDetailsOfEachRow(widget, context) {
    const listed = widget.detail.flatMap((field) => "rows" in field ? [field.rows] : []);
    if (listed.length === 0) return;
    for (const row of asRows(await resolveBinding(widget.rows, context).catch(() => null))) {
      for (const binding of listed) await resolveBinding(binding, { ...context, scopeId: String(row.id) }).catch(() => null);
    }
  }
  var READ_OF_A_ROW_WITHOUT_THE_PAGE_NAMING_IT = ["wording", "key", "label", "value"];
  function notePropertiesLookedUp(index) {
    const namesOf = /* @__PURE__ */ new Map();
    const note = (thingId, name) => {
      const names = namesOf.get(thingId);
      if (names) names.add(name);
      else namesOf.set(thingId, /* @__PURE__ */ new Set([name]));
    };
    let written = "";
    let isWritten3 = /* @__PURE__ */ new Map();
    const isTakenOfARow = (name) => {
      const known = isWritten3.get(name) ?? (READ_OF_A_ROW_WITHOUT_THE_PAGE_NAMING_IT.includes(name) || written.includes(name));
      isWritten3.set(name, known);
      return known;
    };
    tellOfPropertiesLookedUp(index, {
      lookedUp: note,
      madeARow: (thingId, names) => names.forEach((name) => {
        if (isTakenOfARow(name)) note(thingId, name);
      })
    });
    return {
      namesOf,
      drawing: (widget) => {
        written = JSON.stringify(widget);
        isWritten3 = /* @__PURE__ */ new Map();
      }
    };
  }
  function notingTheRangesRead(reads, { answers, statesAsked }) {
    return {
      ...reads,
      thingsInState: (state, narrowing) => {
        statesAsked.add(state);
        return reads.thingsInState(state, narrowing);
      },
      thingRanges: async (thingId) => {
        const ranges = await reads.thingRanges(thingId);
        if (ranges) answers.set(rangesPath(thingId), ranges);
        return ranges;
      }
    };
  }
  async function lookUpThePage(index, page, scopeIds, language, host) {
    const { sections, compare } = page.specification;
    const { noted, reachedAndNotHeld } = noteLookups(index);
    const { namesOf, drawing } = notePropertiesLookedUp(index);
    const { listening, answered } = noteIdentifiersAnswered(host);
    const ranges = { answers: /* @__PURE__ */ new Map(), statesAsked: /* @__PURE__ */ new Set() };
    for (const scopeId of scopeIds) {
      const asking = contextFor(index, scopeId, language, listening, compare?.archetype);
      const context = { ...asking, reads: notingTheRangesRead(asking.reads, ranges) };
      if (scopeId === null) scopeEntities(page.specification, index);
      else index.byId.get(scopeId);
      for (const widget of sections.flatMap((section) => section.widgets)) {
        drawing(widget);
        await lookUpWhatIsDrawn(widget, context);
      }
    }
    namesOf.set(page.id, /* @__PURE__ */ new Set([...namesOf.get(page.id) ?? [], DASHBOARD_SPECIFICATION_PROPERTY]));
    const roles = [PAGE_ROLE_ID, PREDICATE_ROLE_ID];
    for (const role of roles) thingIdBoundBy(role, index);
    index.predicateNameToId.get(IS_PREDICATE);
    const listedAndNotHeld = [...reachedAndNotHeld].filter((id) => answered.has(id));
    const used = /* @__PURE__ */ new Set([page.id, ...roles, ...noted, ...listedAndNotHeld]);
    for (const id of used) for (const kind of index.isParents.get(id) ?? []) used.add(kind);
    return { used, namesOf: withWhatTheKindsHold(namesOf, index), ranges };
  }
  function withWhatTheKindsHold(namesOf, index) {
    const held2 = /* @__PURE__ */ new Map();
    for (const [thingId, names] of namesOf) {
      const holders = /* @__PURE__ */ new Set([thingId]);
      for (const holder of holders) {
        const heldHere = held2.get(holder) ?? /* @__PURE__ */ new Set();
        held2.set(holder, heldHere);
        names.forEach((name) => heldHere.add(name));
        index.isParents.get(holder)?.forEach((kind) => holders.add(kind));
      }
    }
    return held2;
  }
  var holdsAny = (held2) => held2 !== null && held2 !== void 0 && Object.keys(held2).length > 0;
  var A_LANGUAGE_TAG = /^[a-z]{2,3}(-[a-z0-9]{2,8})*$/i;
  function wordsInOneLanguage(text, language) {
    const words = wordingIn(text);
    if (!words || !Object.keys(words).every((tag2) => A_LANGUAGE_TAG.test(tag2))) return text;
    const tag = [language, primarySubtag(language), BASE_LANGUAGE].find((candidate) => words[candidate] !== void 0);
    return tag === void 0 ? text : JSON.stringify({ [tag]: words[tag] });
  }
  function descriptionInOneLanguage(text, language) {
    const description = parseSpecification(text);
    if (!description?.translations) return text;
    const translations = Object.fromEntries(
      Object.entries(description.translations).filter(([tag]) => tag === language || tag === primarySubtag(language))
    );
    return JSON.stringify({ ...description, translations });
  }
  function valueHanded(name, held2, language) {
    if (typeof held2 === "string")
      return name === DASHBOARD_SPECIFICATION_PROPERTY ? descriptionInOneLanguage(held2, language) : wordsInOneLanguage(held2, language);
    if (held2 === null || typeof held2 !== "object" || !("value" in held2) || typeof held2.value !== "string") return held2;
    return { ...held2, value: valueHanded(name, held2.value, language) };
  }
  function thingHanded(thing, names, language) {
    const lookedUp = (held2) => Object.fromEntries(
      Object.entries(held2).filter(([name]) => names.has(name)).map(([name, value]) => [name, valueHanded(name, value, language)])
    );
    const setsLookedUp = (sets) => Object.fromEntries(
      Object.entries(sets).flatMap(([source, { SourceId, SourceName, ...set }]) => {
        const Properties = lookedUp(set.Properties);
        const Inherited = setsLookedUp(set.Inherited ?? {});
        if (!holdsAny(Properties) && !holdsAny(Inherited)) return [];
        return [[source, { SourceId, SourceName, Properties, ...holdsAny(Inherited) ? { Inherited } : {} }]];
      })
    );
    const { Id, Name, IsArchetype } = thing;
    const DerivedProperties = lookedUp(thing.DerivedProperties ?? {});
    const InheritedOverrides = setsLookedUp(thing.InheritedOverrides ?? {});
    return {
      Id,
      Name,
      IsArchetype,
      Properties: lookedUp(thing.Properties),
      ...holdsAny(DerivedProperties) ? { DerivedProperties } : {},
      ...holdsAny(InheritedOverrides) ? { InheritedOverrides } : {}
    };
  }
  function relationshipHanded({ Id, Name, SubjectId, PredicateId, TargetId, Properties }) {
    return { Id, ...Name ? { Name } : {}, SubjectId, PredicateId, TargetId, ...holdsAny(Properties) ? { Properties } : {} };
  }
  function rangesHanded(ranges, states, language) {
    const asked = (all) => all.filter((range) => states.has(range.Name)).map((range) => range.Wording ? { ...range, Wording: wordsInOneLanguage(range.Wording, language) } : range);
    const inherited = (sets) => sets.map((set) => ({ ...set, Ranges: asked(set.Ranges), Inherited: inherited(set.Inherited) }));
    return { ...ranges, OwnRanges: asked(ranges.OwnRanges), InheritedRanges: inherited(ranges.InheritedRanges) };
  }
  var NO_NAMES = /* @__PURE__ */ new Set();
  function handedToAView({ used, namesOf, ranges }, things, relationships, language) {
    return {
      things: things.filter((thing) => used.has(thing.Id)).map((thing) => thingHanded(thing, namesOf.get(thing.Id) ?? NO_NAMES, language)),
      relationships: relationships.filter((one) => used.has(one.SubjectId) && used.has(one.PredicateId) && used.has(one.TargetId)).map(relationshipHanded),
      ranges: Object.fromEntries([...ranges.answers].map(([path, answer]) => [path, JSON.stringify(rangesHanded(answer, ranges.statesAsked, language))]))
    };
  }
  function comparedRows(readings) {
    const rows = [];
    const notCompared = [];
    readings[0].forEach((section, sectionAt) => section.widgets.forEach((first, widgetAt) => {
      const each = readings.map((reading) => reading[sectionAt].widgets[widgetAt]);
      const named = {
        ...section.title !== void 0 ? { section: section.title } : {},
        ...first.title !== void 0 ? { widget: first.title } : {}
      };
      const unreadable2 = each.find((widget) => widget.unreadable !== void 0)?.unreadable;
      if (unreadable2 !== void 0) {
        notCompared.push({ ...named, type: first.type, because: unreadable2 });
      } else if (first.type === "kpi") {
        rows.push({ ...named, kind: "figure", values: each.map(({ value, worded, unit }) => ({ value, worded, ...unit !== void 0 ? { unit } : {} })) });
      } else if (first.type === "working") {
        first.rows.forEach((row, rowAt) => rows.push({
          ...named,
          kind: "figure",
          label: row.label,
          values: each.map((widget) => widget.rows[rowAt]).map(({ value, worded, unit }) => ({ value, worded, ...unit !== void 0 ? { unit } : {} }))
        }));
      } else if (first.type === "verdict") {
        first.rows.forEach((row, rowAt) => rows.push({
          ...named,
          kind: "verdict",
          label: row.label,
          values: each.map((widget) => ({
            verdicts: widget.rows[rowAt].verdicts.map(({ state, sentence }) => ({ state, sentence }))
          }))
        }));
      } else {
        notCompared.push({ ...named, type: first.type });
      }
    }));
    return { rows, notCompared };
  }
  var NOT_A_PAGE = "The description cannot be read as a page";
  var isATypeOfWidget = (type) => typeof type === "string" && WIDGET_TYPES.includes(type);
  function descriptionRead(descriptionJson) {
    const specification = parseSpecification(descriptionJson);
    if (!specification) throw new Error(`${NOT_A_PAGE}: it has to be a JSON object holding a list of sections.`);
    if (typeof specification.title !== "string") throw new Error(`${NOT_A_PAGE}: it has no title.`);
    for (const section of specification.sections) {
      if (!section || !Array.isArray(section.widgets)) throw new Error(`${NOT_A_PAGE}: a section holds no list of widgets.`);
      for (const widget of section.widgets) {
        if (!widget || !isATypeOfWidget(widget.type)) throw new Error(`${NOT_A_PAGE}: ${quoted(String(widget?.type))} is not a type of widget.`);
        const unknown = slotsOf(widget).find((binding) => !BINDING_KINDS.includes(binding.kind));
        if (unknown) throw new Error(`${NOT_A_PAGE}: ${quoted(String(unknown.kind))} is not a kind of binding.`);
      }
    }
    return specification;
  }
  function pageNamedIn(replaces, published) {
    const named = published.find((page) => page.id === replaces) ?? published.find((page) => page.name === replaces);
    if (!named) throw new Error(`No page is published as ${quoted(replaces)}, so there is nothing for replaces to name.`);
    return named;
  }
  function inKeyOrder(value) {
    if (Array.isArray(value)) return value.map(inKeyOrder);
    if (!value || typeof value !== "object") return value;
    const keys = Object.keys(value).sort();
    return Object.fromEntries(keys.map((key) => [key, inKeyOrder(value[key])]));
  }
  function describesTheSamePage(held2, sent) {
    const compared = (specification) => JSON.stringify(inKeyOrder({ ...specification, designed: void 0 }));
    return compared(held2) === compared(sent);
  }
  function findingsOf(specification, name, answers) {
    try {
      return checkDesign(specification, name, answers);
    } catch (unreadable2) {
      throw new Error(`${NOT_A_PAGE}: ${messageOf(unreadable2)}`);
    }
  }
  function identifiersAskedOf(specification, name) {
    const asked = /* @__PURE__ */ new Set();
    const noted = (referenced) => {
      asked.add(referenced);
      return true;
    };
    findingsOf(specification, name, {
      isKind: noted,
      isPredicate: noted,
      statesOf: () => void 0,
      propertiesOf: () => void 0,
      holdsProperty: (kind, property) => {
        asked.add(kind);
        asked.add(propertyReference(property).source);
        return void 0;
      },
      iconsTaken: /* @__PURE__ */ new Set(),
      compareKind: specification.compare?.archetype
    });
    return [...asked].filter((referenced) => typeof referenced === "string" && hasTheShapeOfAnIdentifier(referenced));
  }
  async function statesRead(kind, host) {
    try {
      return statesOf(JSON.parse(await host.get(rangesPath(kind.Id))));
    } catch {
      throw new Error(`The states of the kind ${quoted(kind.Name)} could not be read, so the description was not checked.`);
    }
  }
  function findingPlaced(finding, specification, language) {
    const section = finding.section === void 0 ? void 0 : specification.sections[finding.section];
    const widget = finding.widget === void 0 ? void 0 : section?.widgets[finding.widget];
    return {
      code: finding.code,
      ...finding.named ? { named: finding.named } : {},
      ...section?.title ? { section: section.title } : {},
      ...widget?.title ? { widget: widget.title } : {},
      sentence: designFindingSentence(finding, language)
    };
  }
  var pageReader = {
    tellWarningsTo(told) {
      toldOfAWarning = told;
    },
    navigationSelector() {
      return JSON.stringify(NAVIGATION_AND_SETTINGS);
    },
    hold(key, thingsJson, relationshipsJson) {
      held.set(key, buildModelIndex(JSON.parse(thingsJson).map(unwrapThing), JSON.parse(relationshipsJson).map(unwrapRelationship)));
    },
    release(key) {
      held.delete(key);
    },
    listPages(key, language) {
      return JSON.stringify(discoverDashboardsFromIndex(indexHeldAs(key), language).map((page) => ({
        id: page.id,
        name: page.name,
        title: textOr(page.specification?.title, page.name),
        address: page.routeKey,
        readable: page.specification !== null
      })));
    },
    listPagesTakingPresses(key) {
      return JSON.stringify(discoverDashboardsFromIndex(indexHeldAs(key)).flatMap((page) => {
        const pressed = pressedWidgetsWritten(page);
        if (pressed.length === 0) return [];
        return [{
          id: page.id,
          title: textOr(page.specification.title, page.name),
          waitingStates: textsOf(pressed.map((widget) => widget.type === "action" && widget.rows?.kind === "stateList" ? widget.rows.state : void 0)),
          choices: textsOf(pressed.flatMap((widget) => widget.type === "form" ? [widget.submit] : (widget.writes?.choices ?? []).map((choice) => choice?.label)))
        }];
      }));
    },
    selectorFor(key, pageId, scopeIdsJson) {
      const page = pageOf(indexHeldAs(key), pageId);
      if (!page.specification) throw new Error(`The description of the page "${page.name}" could not be read.`);
      return JSON.stringify(selectionReadOnce(page.specification, JSON.parse(scopeIdsJson)));
    },
    /** What one Thing needs sent for its figures to be explained: the Thing, the kinds it is, and the
     *  Things that word its inputs, with the kinds whose members hold an input where it totals over them. */
    selectorForThing(thingId, memberKindsJson) {
      const memberKinds = JSON.parse(memberKindsJson);
      const selector = {
        ids: [thingId, PROPERTY_NAME_ROLE],
        boundTypes: [PROPERTY_NAME_ROLE],
        names: [IS_PREDICATE, BINDS_PREDICATE_NAME, NAMES_PROPERTY_OF_PREDICATE, ...memberKinds],
        traverse: [
          { predicate: NAMES_PROPERTY_OF_PREDICATE, direction: "outgoing", depth: 1 },
          { predicate: BINDS_PREDICATE_NAME, direction: "outgoing", depth: 1 }
        ]
      };
      return JSON.stringify(selector);
    },
    /** The kinds whose members hold an input of the Thing's figures, which have to be loaded as well
     *  before those inputs can be named in the reader's language. */
    memberKindsOf(key, thingId) {
      const index = indexHeldAs(key);
      const kinds = inputsOf(thingOf(index, thingId), index).inputs.flatMap((input) => input.memberKind ? [input.memberKind] : []);
      return JSON.stringify([...new Set(kinds)]);
    },
    scopesOf(key, pageId, language) {
      const index = indexHeldAs(key);
      const page = pageOf(index, pageId);
      return JSON.stringify(page.specification ? scopeEntities(page.specification, index, language) : []);
    },
    async readPage(key, pageId, scopeId, language, host) {
      const index = indexHeldAs(key);
      const page = pageOf(index, pageId);
      return JSON.stringify({ page: page.name, scopeId, language, sections: await sectionsRead(index, page, scopeId, language, host) });
    },
    /** The Things and relationships are given again as they were selected, because those held have lost how their values were written. */
    async drawnFrom(key, pageId, scopeIdsJson, language, thingsJson, relationshipsJson, host) {
      const index = indexHeldAs(key);
      const lookups = await lookUpThePage(index, pageOf(index, pageId), JSON.parse(scopeIdsJson), language, host);
      return JSON.stringify(handedToAView(lookups, JSON.parse(thingsJson), JSON.parse(relationshipsJson), language));
    },
    async comparePage(key, pageId, scopeIdsJson, language, host) {
      const index = indexHeldAs(key);
      const page = pageOf(index, pageId);
      const scopeIds = JSON.parse(scopeIdsJson);
      const readings = [];
      for (const scopeId of scopeIds) readings.push(await sectionsRead(index, page, scopeId, language, host));
      return JSON.stringify({
        page: page.name,
        language,
        things: scopeIds.map((scopeId) => ({ id: scopeId, name: thingOf(index, scopeId).Name })),
        ...comparedRows(readings)
      });
    },
    async listInputs(key, thingId, figure, language, host) {
      const index = indexHeldAs(key);
      const ranges = await readsAnsweredBy(host).thingRanges(thingId);
      return JSON.stringify(await inputsListed(index, thingOf(index, thingId), figure, language, ranges));
    },
    inputOfThing(key, thingId, property) {
      const index = indexHeldAs(key);
      const thing = thingOf(index, thingId);
      return JSON.stringify({
        thing: { id: thing.Id, name: thing.Name, isKind: index.archetypeIds.has(thing.Id) },
        property,
        ...holdingOf(thing, property, index),
        ...statingOf(thing, property, index, boundsDeclaredIn(index))
      });
    },
    async figuresOfThing(key, thingId, language, host) {
      const index = indexHeldAs(key);
      const thing = thingOf(index, thingId);
      const ranges = await readsAnsweredBy(host).thingRanges(thingId);
      const values = effectiveProperties(thing, index);
      const held2 = new Set(statesHeldBy(thing));
      return JSON.stringify({
        thing: { id: thing.Id, name: thing.Name },
        figures: Object.keys(effectiveDerivedDefinitions(thing, index)).map((figure) => ({
          figure,
          value: values[figure] ?? null,
          worded: formatNumberIn(nullableNumber(values[figure]), void 0, language),
          judgedBy: judgementsOf(thing, figure, ranges)
        })),
        statesHeld: [...held2],
        ranges: everyRangeOf(ranges).map((range) => ({ state: range.Name, criteria: range.Criteria, held: held2.has(range.Name) }))
      });
    },
    async inputsOfThing(key, thingId, figure, language, host) {
      const index = indexHeldAs(key);
      const thing = thingOf(index, thingId);
      const ranges = await readsAnsweredBy(host).thingRanges(thingId);
      return JSON.stringify(await inputsRead(index, thing, figure, language, ranges));
    },
    originOf(key, thingId, property) {
      const index = indexHeldAs(key);
      const thing = thingOf(index, thingId);
      return JSON.stringify({ thing: { id: thing.Id, name: thing.Name }, property, ...holdingOf(thing, property, index), assumedFrom: valueOrigin(thing, property, index).assumedFrom });
    },
    pageRole() {
      return PAGE_ROLE_ID;
    },
    /** No Thing of a kind is asked for, so the cost does not grow with the model. */
    selectorForDescription(name, descriptionJson) {
      const selector = {
        ...NAVIGATION_AND_SETTINGS,
        ids: [.../* @__PURE__ */ new Set([...NAVIGATION_AND_SETTINGS.ids, ...identifiersAskedOf(descriptionRead(descriptionJson), name ?? "")])],
        includeLaterMatches: false
      };
      return JSON.stringify(selector);
    },
    async checkDescription(key, nameAsked, descriptionJson, replaces, language, host) {
      const index = indexHeldAs(key);
      const specification = descriptionRead(descriptionJson);
      const published = discoverDashboardsFromIndex(index);
      const replaced = replaces === null ? void 0 : pageNamedIn(replaces, published);
      const asked = nameAsked?.trim() ?? "";
      if (replaced && asked && asked !== replaced.name) throw new Error("With replaces the page keeps its name; leave name out.");
      if (!replaced && !asked) throw new Error("A new page needs a name.");
      const name = replaced?.name ?? asked;
      const publishedUnderTheName = replaced ? void 0 : published.find((page) => page.name === name);
      if (publishedUnderTheName?.specification && describesTheSamePage(publishedUnderTheName.specification, specification))
        return JSON.stringify({ refusals: [], warnings: [], name, alreadyPublished: { id: publishedUnderTheName.id, name } });
      const iconsTaken = new Set(published.filter((page) => page.id !== replaced?.id).map((page) => page.specification?.icon).filter((icon) => !!icon));
      const answersWith = (statesOfKind) => ({
        isKind: (kind) => !!kindWithId(kind, index),
        isPredicate: (predicate) => index.predicateIdToName.has(predicate),
        statesOf: statesOfKind,
        propertiesOf: (kind) => kindWithId(kind, index) ? propertiesOf(kind, index) : void 0,
        holdsProperty: (kind, property) => kindHoldsProperty(kind, property, index),
        iconsTaken,
        compareKind: specification.compare?.archetype
      });
      const kindsWithAStateNamed = /* @__PURE__ */ new Set();
      findingsOf(specification, name, answersWith((kind) => {
        kindsWithAStateNamed.add(kind);
        return void 0;
      }));
      const states = /* @__PURE__ */ new Map();
      for (const kind of kindsWithAStateNamed) {
        const held2 = kindWithId(kind, index);
        if (held2) states.set(kind, await statesRead(held2, host));
      }
      const heldByPublishedPages = checkAgainstPublishedPages(
        name,
        specification.title,
        published.map((page) => ({ id: page.id, name: page.name, title: page.specification?.title, designed: page.specification?.designed === true })),
        replaced?.id
      );
      const findings = [...findingsOf(specification, name, answersWith((kind) => states.get(kind))), ...heldByPublishedPages];
      const pageKind = thingIdBoundBy(PAGE_ROLE_ID, index);
      const isPredicate = index.predicateNameToId.get(IS_PREDICATE);
      const placedWhere = (severity) => findings.filter((finding) => finding.severity === severity).map((finding) => findingPlaced(finding, specification, language));
      const refusals = placedWhere("refusal");
      return JSON.stringify({
        refusals,
        warnings: placedWhere("warning"),
        name,
        ...replaced ? { replaces: { id: replaced.id, name: replaced.name } } : {},
        ...pageKind ? { pageKind } : {},
        ...isPredicate ? { isPredicate } : {},
        ...refusals.length === 0 ? { description: JSON.stringify({ ...specification, designed: true }) } : {}
      });
    },
    async listActions(key, pageId, widgetTitle, scopeId, row, limit, language, host) {
      const { page, context } = pageInHand(key, pageId, scopeId, language, host);
      if (row !== null) {
        if (widgetTitle === null) throw new Error("A row is named with the action widget that lists it.");
        const inHand = await rowInHand(page, widgetTitle, row, context, language);
        const listed = { widget: widgetTitle, ...await rowsWithTheirChanges(inHand.widget, [inHand.row], context), rowsNotShown: 0, choices: await choicesListed(inHand, inHand.row) };
        return JSON.stringify({ page: page.name, actionLists: [listed], forms: [] });
      }
      const pressed = widgetTitle === null ? widgetsOf(page).filter(isPressed) : [pressedWidgetOf(page, widgetTitle)];
      const actionLists = [];
      const forms = [];
      for (const widget of pressed) {
        try {
          if (widget.type === "form") {
            forms.push(await formListed(widget, context));
          } else {
            const inHand = await actionListInHand(widget, context, language);
            actionLists.push({
              widget: widget.title,
              ...await rowsWithTheirChanges(widget, inHand.rows.slice(0, limit), context),
              rowsNotShown: Math.max(0, inHand.rows.length - limit),
              choices: await choicesListed(inHand)
            });
          }
        } catch (refused) {
          (widget.type === "form" ? forms : actionLists).push(unreadable(widget, refused));
        }
      }
      const nothingToPress = pressed.length === 0 ? { nothingToPress: "This page holds no action list and no form, so there is nothing on it to press." } : {};
      return JSON.stringify({ page: page.name, actionLists, forms, ...nothingToPress });
    },
    async composePress(key, pageId, widgetTitle, scopeId, row, choiceKey, answersJson, language, host) {
      const { page, context } = pageInHand(key, pageId, scopeId, language, host);
      const pressed = pressedWidgetOf(page, widgetTitle);
      if (pressed.type === "form") {
        if (row !== null || choiceKey !== null) throw new Error("A press on a form names no row and no choice.");
        const { entered: entered2, post } = await formFilled(pressed, widgetTitle, answersJson, context);
        return JSON.stringify({ widget: widgetTitle, writes: [{ write: "post", via: post.via, body: formRequest(pressed, entered2, post.act) }] });
      }
      if (row === null || choiceKey === null) throw new Error("A press on an action list names the row and the choice.");
      const inHand = await rowInHand(page, widgetTitle, row, context, language);
      const offered = choiceKeyed(inHand, choiceKey);
      const fields = asksOf(inHand.widget, offered.choice);
      const refused = pressRefusedFor(fields, offered.choice.changes !== void 0);
      if (refused) throw new Error(`${refused} The choice: ${quoted(offered.choice.label)}`);
      const entered = enteredFrom(answersJson, fields, await rostersOf(inHand, offered), "choice");
      const composed = pressOf(inHand.widget, inHand.row, offered, entered, (predicate) => relationshipTypeOf(predicate, inHand.context.index), (id) => inHand.context.index.byId.get(id)?.Name);
      if ("refusal" in composed) throw new Error(composed.refusal);
      return JSON.stringify({
        widget: widgetTitle,
        row: rowNamed(inHand.widget, inHand.row, language),
        choice: { key: offered.key, label: offered.choice.label, ...standsFor(inHand, offered) },
        writes: composed.writes
      });
    },
    async checkForm(key, pageId, widgetTitle, scopeId, answersJson, language, host) {
      const { page, context } = pageInHand(key, pageId, scopeId, language, host);
      const form = pressedWidgetOf(page, widgetTitle);
      if (form.type !== "form") throw new Error(`Only a form offers a check, so this action list offers no check: ${quoted(widgetTitle)}`);
      const { entered, post } = await formFilled(form, widgetTitle, answersJson, context);
      if (!form.preview) throw new Error(`This form offers no check: ${quoted(widgetTitle)}`);
      const throughTheReads = { ...context.reads, press: async (path, body) => JSON.parse(await host.post(path, JSON.stringify(body))) };
      const answer = await postToEndpoint(throughTheReads, post.via, formRequest(form, entered, form.preview.act));
      return JSON.stringify({
        widget: widgetTitle,
        check: form.preview.label,
        ...answer.error === void 0 ? { said: answer.said ?? "" } : { refused: answer.error }
      });
    },
    async sendPress(writesJson, writes) {
      return JSON.stringify(await sendPress(JSON.parse(writesJson), writesAnsweredBy(writes)));
    },
    async explain(key, thingId, figure, language, host) {
      const index = indexHeldAs(key);
      const thing = thingOf(index, thingId);
      const context = contextFor(index, thingId, language, host);
      const ranges = await context.reads.thingRanges(thingId);
      const worked = asRows(await resolveBinding({ kind: "working", thing: thingId, property: figure }, context));
      const read = await inputsRead(index, thing, figure, language, ranges);
      return JSON.stringify({
        thing: read.thing,
        figure,
        ...holdingOf(thing, figure, index),
        worded: formatNumberIn(nullableNumber(effectiveProperties(thing, index)[figure]), void 0, language),
        judgedBy: judgementsOf(thing, figure, ranges),
        workedOutFrom: workingRuns(worked, language),
        inputs: read.inputs,
        inputsLeftOut: read.leftOut
      });
    }
  };
  globalThis.pageReader = pageReader;
})();
