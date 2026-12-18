// Talks to one of the page's .NET workers: requests carry an id, and the worker answers each
// with { type: 'reply', id, result }. Both workers post { type: 'ready' } once .NET has started,
// or { type: 'failed', message } if it couldn't.

export class WorkerClient {
  constructor(url) {
    this.url = url;
    this.start();
  }

  start() {
    this.worker = new Worker(this.url, { type: 'module' });
    this.waiting = new Map();
    this.next = 1;
    this.ready = new Promise((resolve, reject) => {
      this.worker.onmessage = ({ data }) => {
        if (data.type === 'ready') resolve();
        else if (data.type === 'failed') reject(new Error(data.message));
        else if (data.type === 'reply') {
          const pending = this.waiting.get(data.id);
          this.waiting.delete(data.id);
          pending?.resolve(data.result);
        }
      };
      this.worker.onerror = event => reject(new Error(event.message || 'The worker failed to start.'));
    });
  }

  /** Sends a request and resolves to the worker's result. */
  async ask(op, request = {}) {
    await this.ready;
    const id = this.next++;
    return new Promise((resolve, reject) => {
      this.waiting.set(id, { resolve, reject });
      this.worker.postMessage({ id, op, ...request });
    });
  }

  /** Ends the worker (it may be stuck) and starts a fresh one. */
  restart() {
    this.worker.terminate();
    for (const pending of this.waiting.values()) pending.reject(new Error('The worker was restarted.'));
    this.start();
  }
}
