const BASE = import.meta.env.VITE_API_URL ?? 'http://localhost:3000';

export class ApiError extends Error {
    constructor(status, message) {
        super(message);
        this.status = status;
    }
}

let onUnauthorized = () => {
};
export const setUnauthorizedHandler = (fn) => {
    onUnauthorized = fn;
};

export const tokenStore = {
    get: () => localStorage.getItem('token'),
    set: (t) => localStorage.setItem('token', t),
    clear: () => localStorage.removeItem('token'),
};

async function request(path, {method = 'GET', body, auth = true} = {}) {
    const headers = {};
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const token = tokenStore.get();
    if (auth && token) headers.Authorization = `Bearer ${token}`;

    let res;
    try {
        res = await fetch(`${BASE}${path}`, {
            method, headers, body: body !== undefined ? JSON.stringify(body) : undefined,
        });
    } catch {
        throw new ApiError(0, 'Cannot reach the server. Check your connection.');
    }

    const data = await res.json().catch(() => null);

    if (!res.ok) {
        if (res.status === 401 && auth) onUnauthorized();
        throw new ApiError(res.status, data?.message ?? 'Something went wrong. Try again.');
    }
    return data;
}

const normalize = (p) => ({
    id: p.id ?? p.paymentId,
    amount: Number(p.amount),
    billType: p.billType ?? p.bill_type,
    status: p.status,
    createdAt: p.createdAt ?? p.created_at ?? null,
});

export const api = {
    register: (data) => request('/auth/register', {method: 'POST', body: data, auth: false}),
    login: (data) => request('/auth/login', {method: 'POST', body: data, auth: false}),

    getPayments: async () => (await request('/payments')).map(normalize),
    getPayment: async (id) => normalize(await request(`/payments/${id}`)),
    createPayment: async (data) => normalize(await request('/payments', {method: 'POST', body: data})),
    updatePayment: async (id, data) => normalize(await request(`/payments/${id}`, {method: 'PATCH', body: data})),
    processPayment: async (id) => {
        const res = await request(`/payments/${id}/process`, {method: 'POST'});
        return normalize(res.payment);
    },
};
