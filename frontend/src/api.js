const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:5000';

export class ApiError extends Error {
    constructor(status, message) {
        super(message);
        this.status = status;
    }
}

let onUnauthorized = () => {};
export const setUnauthorizedHandler = (fn) => { onUnauthorized = fn; };

export const tokenStore = {
    get: () => localStorage.getItem('token'),
    set: (token) => localStorage.setItem('token', token),
    clear: () => localStorage.removeItem('token'),
};

async function request(path, { method = 'GET', body, auth = true, extraHeaders = {} } = {}) {
    const headers = {};
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const token = tokenStore.get();
    if (auth && token) headers.Authorization = `Bearer ${token}`;
    Object.assign(headers, extraHeaders);

    let response;
    try {
        response = await fetch(`${BASE}${path}`, {
            method, headers, body: body !== undefined ? JSON.stringify(body) : undefined,
        });
    } catch {
        throw new ApiError(0, 'Cannot reach the server. Check your connection.');
    }

    const data = await response.json().catch(() => null);
    if (!response.ok) {
        if (response.status === 401 && auth) onUnauthorized();
        throw new ApiError(response.status, data?.message ?? 'Something went wrong. Try again.');
    }
    return data;
}

const normalize = (payment) => ({
    id: payment.id ?? payment.paymentId,
    amount: Number(payment.amount),
    billType: payment.billType ?? payment.bill_type,
    status: payment.status,
    createdAt: payment.createdAt ?? payment.created_at ?? null,
});

export const api = {
    register: (data) => request('/auth/register', { method: 'POST', body: data, auth: false }),
    login: (data) => request('/auth/login', { method: 'POST', body: data, auth: false }),
    getPayments: async () => (await request('/payments')).map(normalize),
    getPayment: async (id) => normalize(await request(`/payments/${id}`)),
    createPayment: async (data, idempotencyKey) => normalize(await request('/payments', {
        method: 'POST', body: data, extraHeaders: { 'Idempotency-Key': idempotencyKey },
    })),
    updatePayment: async (id, data) => normalize(await request(`/payments/${id}`, { method: 'PATCH', body: data })),
    processPayment: async (id) => {
        const response = await request(`/payments/${id}/process`, { method: 'POST' });
        return normalize(response.payment);
    },
};
